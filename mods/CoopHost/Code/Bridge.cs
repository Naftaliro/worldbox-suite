using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CoopHost
{
    /// <summary>
    /// The link between the game and the co-op app (Kestrel's Nest or WorldBox Studio) on the same PC. It listens on 127.0.0.1 only, so
    /// nothing outside this computer can reach it; Studio does the hosting, the encryption and the
    /// guests. Studio proves it's the player's own copy with a token from coop_bridge.json in the
    /// mod's data folder (only programs running as this Windows user can read it).
    ///
    /// Frames both ways: a 4-byte little-endian length, then a kind byte, then the payload.
    /// Kind 1 is UTF-8 JSON, kind 2 (game to Studio only) is a deflated map update.
    /// </summary>
    public class Bridge
    {
        public const byte KindJson = 1;
        public const byte KindMap = 2;
        private const int MaxFrame = 4 * 1024 * 1024;   // Studio's messages are small
        private const int MaxPendingOut = 96;             // frames waiting for Studio before map/state ones are skipped

        private readonly int _port;
        private readonly string _token;
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _running;

        private TcpClient _client;
        private NetworkStream _stream;
        private readonly object _clientLock = new object();
        private readonly BlockingCollection<byte[]> _out = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
        private int _pendingOut;

        /// <summary>Messages from Studio, for the main thread.</summary>
        public readonly ConcurrentQueue<JObject> Incoming = new ConcurrentQueue<JObject>();

        /// <summary>Raised on the main thread's next drain when Studio has just connected (and proved itself).</summary>
        public volatile bool JustConnected;
        public volatile bool Connected;
        public string LastError { get; private set; } = "";
        public int Port => _port;

        public Bridge(int port, string token)
        {
            _port = port;
            _token = token;
        }

        public bool Start()
        {
            if (_running) return true;
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, _port);
                _listener.Start();
                _running = true;
                LastError = "";
                _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "CoopHostBridge" };
                _acceptThread.Start();
                new Thread(WriteLoop) { IsBackground = true, Name = "CoopHostBridgeOut" }.Start();
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                _running = false;
                Debug.LogWarning($"[CoopHost] Couldn't open the local link on port {_port}: {e.Message}");
                return false;
            }
        }

        public void Stop()
        {
            _running = false;
            try { _listener?.Stop(); } catch { }
            Drop();
            _out.CompleteAdding();
        }

        /// <summary>Queue a message for Studio. Map and state updates are skipped while Studio is behind.</summary>
        public void Send(byte kind, byte[] payload, bool droppable)
        {
            if (!Connected) return;
            if (droppable && Volatile.Read(ref _pendingOut) > MaxPendingOut) return;
            var frame = new byte[5 + payload.Length];
            BitConverter.GetBytes(1 + payload.Length).CopyTo(frame, 0);
            frame[4] = kind;
            Buffer.BlockCopy(payload, 0, frame, 5, payload.Length);
            Interlocked.Increment(ref _pendingOut);
            try { _out.Add(frame); } catch { Interlocked.Decrement(ref _pendingOut); }
        }

        public void SendJson(JObject msg, bool droppable = false) => Send(KindJson, Encoding.UTF8.GetBytes(msg.ToString(Newtonsoft.Json.Formatting.None)), droppable);

        private void WriteLoop()
        {
            try
            {
                foreach (byte[] frame in _out.GetConsumingEnumerable())
                {
                    Interlocked.Decrement(ref _pendingOut);
                    NetworkStream s;
                    lock (_clientLock) s = _stream;
                    if (s == null) continue;
                    try { s.Write(frame, 0, frame.Length); }
                    catch { Drop(); }
                }
            }
            catch { }
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                TcpClient c;
                try { c = _listener.AcceptTcpClient(); }
                catch { if (!_running) return; Thread.Sleep(200); continue; }
                new Thread(() => Serve(c)) { IsBackground = true, Name = "CoopHostBridgeIn" }.Start();
            }
        }

        private void Serve(TcpClient c)
        {
            try
            {
                c.NoDelay = true;
                var s = c.GetStream();
                // the first message must be the token, within a few seconds
                c.ReceiveTimeout = 5000;
                JObject auth = ReadJson(s);
                if (auth == null || (string)auth["t"] != "auth" || !TokenMatches((string)auth["token"]))
                {
                    c.Close();
                    return;
                }
                c.ReceiveTimeout = 0;
                // a newer Studio connection replaces the old one
                Drop();
                lock (_clientLock)
                {
                    _client = c;
                    _stream = s;
                }
                Connected = true;
                JustConnected = true;
                while (_running)
                {
                    JObject msg = ReadJson(s);
                    if (msg == null) break;
                    if (Incoming.Count < 2048) Incoming.Enqueue(msg);
                }
            }
            catch { }
            finally
            {
                lock (_clientLock)
                {
                    if (_client == c) { _client = null; _stream = null; Connected = false; }
                }
                try { c.Close(); } catch { }
            }
        }

        private void Drop()
        {
            lock (_clientLock)
            {
                try { _client?.Close(); } catch { }
                _client = null;
                _stream = null;
                Connected = false;
            }
        }

        private bool TokenMatches(string got)
        {
            if (got == null || got.Length != _token.Length) return false;
            int diff = 0;
            for (int i = 0; i < got.Length; i++) diff |= got[i] ^ _token[i];
            return diff == 0;
        }

        private static JObject ReadJson(Stream s)
        {
            byte[] head = ReadExactly(s, 4);
            if (head == null) return null;
            int len = BitConverter.ToInt32(head, 0);
            if (len < 1 || len > MaxFrame) return null;
            byte[] body = ReadExactly(s, len);
            if (body == null || body[0] != KindJson) return null;
            try { return JObject.Parse(Encoding.UTF8.GetString(body, 1, len - 1)); }
            catch { return null; }
        }

        private static byte[] ReadExactly(Stream s, int n)
        {
            var buf = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = s.Read(buf, got, n - got);
                if (r <= 0) return null;
                got += r;
            }
            return buf;
        }
    }
}
