using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using NeoModLoader.api;
using Newtonsoft.Json;
using UnityEngine;

namespace LinkedContinents
{
    public class Main : MonoBehaviour, IMod
    {
        public static Main Instance { get; private set; }
        public static LinkedContinentsConfig Settings { get; private set; }

        public static int FleetsSent { get; private set; }
        public static int FleetsReceived { get; private set; }

        private static readonly FieldInfo MapStatsField = AccessTools.Field(typeof(MapBox), "map_stats");
        private static readonly FieldInfo ActorDataField = AccessTools.Field(typeof(Actor), "data");
        private static readonly FieldInfo BoatPassengersField = AccessTools.Field(typeof(Boat), "_passengers");
        private static readonly MethodInfo SetKingdomMethod = AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) });

        private ModDeclare _declare;
        private GameObject _gameObject;
        private string _queuePath;
        private bool _showHud = false;
        private GuiOverlayRunner _panelRunner;
        private float _scanTimer = 0f;
        private float _lastUpdateWarnTime = -99f;
        private int _pendingIncoming = 0;
        private Rect _windowRect = new Rect(18, 320, 330, 330);

        public ModDeclare GetDeclaration() => _declare;
        public GameObject GetGameObject() => _gameObject;
        public string GetUrl() => "https://github.com/naftaliro/worldbox-suite";

        public void OnLoad(ModDeclare pModDecl, GameObject pGameObject)
        {
            Instance = this;
            _declare = pModDecl;
            _gameObject = pGameObject;
            _panelRunner = pGameObject.AddComponent<GuiOverlayRunner>();
            _panelRunner.Configure(true, DrawPanelGui);

            Settings = LinkedContinentsConfig.LoadOrCreate(_declare.FolderPath);
            _queuePath = SuiteData.WritePath(_declare.FolderPath, "portal_queue.json");
            RefreshPendingCount();

            Debug.Log($"[LinkedContinents] Loaded v{_declare.Version} (queue={_queuePath})");
        }

        public void OnUnload()
        {
            Debug.Log("[LinkedContinents] Unloaded.");
        }

        public void ToggleHud()
        {
            _showHud = !_showHud;
            if (_panelRunner != null) _panelRunner.enabled = _showHud;
            if (_showHud) RefreshPendingCount();
        }

        /// <summary>For SuiteHub's Suite: Windows tab (its button lights up while the window is open).</summary>
        public bool PanelOpen => _showHud;

        public bool GetState(string key)
        {
            if (Settings == null) return false;
            if (key == "auto") return Settings.AutoEdgeTransfers;
            return false;
        }

        public string ToggleAutoTransfers()
        {
            Settings.AutoEdgeTransfers = !Settings.AutoEdgeTransfers;
            Settings.Save(_declare.FolderPath);
            if (Settings.AutoEdgeTransfers && !HasDistinctTarget())
            {
                return "Auto Ocean Portals: ON, waiting for a target world (set it in the F11 panel)";
            }
            return $"Auto Ocean Portals ({Settings.OutboundEdge}): {(Settings.AutoEdgeTransfers ? "ON" : "OFF")}";
        }

        public string SendExpeditionNow()
        {
            int before = FleetsSent;
            LaunchManualExpedition();
            return FleetsSent > before
                ? $"Dispatched expedition fleet via {Settings.OutboundEdge} ocean portal!"
                : "No eligible kingdom army found to dispatch.";
        }

        public string ReceiveFleetsNow()
        {
            int before = FleetsReceived;
            ReceiveIncomingFleets();
            return FleetsReceived > before
                ? $"Landed {FleetsReceived - before} incoming expedition fleet(s)!"
                : "No incoming fleets waiting for this world.";
        }

        private string CurrentWorldName()
        {
            var world = MapBox.instance;
            if (world != null && MapStatsField?.GetValue(world) is MapStats stats && !string.IsNullOrEmpty(stats.name))
            {
                return stats.name;
            }
            return "Unknown World";
        }

        private static ActorData GetActorData(Actor a)
        {
            return a != null ? ActorDataField?.GetValue(a) as ActorData : null;
        }

        private static IEnumerable<Actor> GetBoatPassengers(Boat boat)
        {
            if (boat == null || BoatPassengersField == null) return null;
            return BoatPassengersField.GetValue(boat) as IEnumerable<Actor>;
        }

        // Beyond this many waiting fleets the oldest are dropped, so a target world that's never opened
        // can't grow the queue file (parsed on the main thread) without end
        private const int MaxQueuedPackets = 200;

        // The queue is the only copy of every unit in transit, so a file that can't be read is set aside
        // (portal_queue.corrupt-<time>.json) instead of being overwritten by the next write
        private bool _queueUnreadable = false;

        private List<PortalFleetPacket> ReadQueue()
        {
            _queueUnreadable = false;
            try
            {
                if (File.Exists(_queuePath))
                {
                    var list = JsonConvert.DeserializeObject<List<PortalFleetPacket>>(File.ReadAllText(_queuePath));
                    if (list != null)
                    {
                        list.RemoveAll(p => p == null || p.Units == null);
                        return list;
                    }
                }
            }
            catch (Exception e)
            {
                _queueUnreadable = true;
                Debug.LogWarning($"[LinkedContinents] Could not read portal queue: {e.Message}");
                try
                {
                    string aside = Path.Combine(Path.GetDirectoryName(_queuePath) ?? "", $"portal_queue.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                    File.Move(_queuePath, aside);
                    Debug.LogWarning($"[LinkedContinents] Kept the unreadable queue as {Path.GetFileName(aside)}");
                    _queueUnreadable = false;
                }
                catch { }
            }
            return new List<PortalFleetPacket>();
        }

        private void WriteQueue(List<PortalFleetPacket> packets)
        {
            if (_queueUnreadable)
            {
                Debug.LogWarning("[LinkedContinents] Not writing the portal queue: the existing file couldn't be read or moved aside.");
                return;
            }
            try
            {
                if (packets.Count > MaxQueuedPackets)
                {
                    packets.RemoveRange(0, packets.Count - MaxQueuedPackets);
                }
                // Write a temp file, then swap it in, so quitting mid-write can't leave half a queue
                string tmp = _queuePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(packets, Formatting.Indented));
                if (!File.Exists(_queuePath))
                {
                    File.Move(tmp, _queuePath);
                }
                else
                {
                    try { File.Replace(tmp, _queuePath, null); }
                    catch
                    {
                        // File.Replace isn't available on every runtime/file system: plain overwrite instead
                        File.Copy(tmp, _queuePath, true);
                        File.Delete(tmp);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LinkedContinents] Could not write portal queue: {e.Message}");
            }
            _queueStamp = DateTime.MinValue;
            RefreshPendingCount();
        }

        // RefreshPendingCount runs every scan; only parse the queue when the file or the world changed
        private DateTime _queueStamp = DateTime.MinValue;
        private string _queueStampWorld = null;

        private void RefreshPendingCount()
        {
            string cur = CurrentWorldName();
            bool exists = File.Exists(_queuePath);
            DateTime stamp = exists ? File.GetLastWriteTimeUtc(_queuePath) : DateTime.MinValue;
            if (!exists)
            {
                _pendingIncoming = 0;
                _queueStamp = DateTime.MinValue;
                return;
            }
            if (stamp == _queueStamp && cur == _queueStampWorld) return;
            _queueStamp = stamp;
            _queueStampWorld = cur;

            int count = 0;
            foreach (var p in ReadQueue())
            {
                if (string.Equals(p.TargetWorld, cur, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(p.TargetWorld))
                    count++;
            }
            _pendingIncoming = count;
        }

        /// <summary>
        /// Auto transfers need a real destination: a named world that isn't this one. Without that a boat
        /// would be removed here and land right back in the same world (or whatever world opens next).
        /// </summary>
        private bool HasDistinctTarget()
        {
            string target = Settings?.LinkedTargetWorld?.Trim();
            return !string.IsNullOrEmpty(target) && !string.Equals(target, CurrentWorldName(), StringComparison.OrdinalIgnoreCase);
        }

        private void Update()
        {
            if (Settings == null) return;

            if (Input.GetKeyDown(Settings.PortalHudKey))
            {
                ToggleHud();
            }

            if (Config.paused || MapBox.instance == null || SmoothLoader.isLoading()) return;

            _scanTimer += Time.deltaTime;
            if (_scanTimer >= Settings.ScanIntervalSeconds)
            {
                _scanTimer = 0f;
                try
                {
                    if (Settings.AutoEdgeTransfers && HasDistinctTarget())
                    {
                        ScanEdgeForDepartingFleets();
                    }
                    if (Settings.AutoReceiveOnLoad)
                    {
                        RefreshPendingCount();
                        if (_pendingIncoming > 0)
                        {
                            ReceiveIncomingFleets();
                        }
                    }
                }
                catch (Exception e)
                {
                    float now = Time.unscaledTime;
                    if (now - _lastUpdateWarnTime >= 30f)
                    {
                        _lastUpdateWarnTime = now;
                        Debug.LogWarning($"[LinkedContinents] Update tick exception: {e.Message}");
                    }
                }
            }
        }

        private bool IsOnOutboundEdge(WorldTile tile)
        {
            int band = Math.Max(2, Settings.EdgeBandTiles);
            switch (Settings.OutboundEdge)
            {
                case OceanEdge.East: return tile.x >= MapBox.width - band;
                case OceanEdge.West: return tile.x < band;
                case OceanEdge.North: return tile.y >= MapBox.height - band;
                case OceanEdge.South: return tile.y < band;
                default: return false;
            }
        }

        private static OceanEdge OppositeEdge(OceanEdge edge)
        {
            switch (edge)
            {
                case OceanEdge.East: return OceanEdge.West;
                case OceanEdge.West: return OceanEdge.East;
                case OceanEdge.North: return OceanEdge.South;
                default: return OceanEdge.North;
            }
        }

        public void ScanEdgeForDepartingFleets()
        {
            var world = MapBox.instance;
            if (world?.units?.units_only_alive == null) return;

            // Read in place (main thread, nothing is removed until after this loop)
            List<Actor> alive = world.units.units_only_alive;
            var toDispatch = new List<Actor>();

            for (int i = 0; i < alive.Count; i++)
            {
                Actor u = alive[i];
                if (u == null || !u.isAlive() || u.current_tile == null || u.kingdom == null || !u.kingdom.isCiv())
                    continue;
                if (u.asset == null || !u.asset.is_boat) continue;
                if (!IsOnOutboundEdge(u.current_tile)) continue;

                Boat boat = u.getSimpleComponent<Boat>();
                var pax = GetBoatPassengers(boat);
                if (pax != null)
                {
                    bool any = false, carriesLeader = false;
                    foreach (Actor p in pax)
                    {
                        if (p == null) continue;
                        any = true;
                        // A boat carrying a king, city leader, army captain or favorite stays: removing
                        // it would behead a kingdom (or lose the player's favorite) without warning
                        if (p.isKing() || p.isCityLeader() || p.is_army_captain || p.isFavorite())
                        {
                            carriesLeader = true;
                            break;
                        }
                    }
                    if (any && !carriesLeader) toDispatch.Add(u);
                }
            }

            if (toDispatch.Count == 0) return;

            var queue = ReadQueue();
            foreach (Actor ship in toDispatch)
            {
                Boat boat = ship.getSimpleComponent<Boat>();
                var rawPax = GetBoatPassengers(boat);
                if (rawPax == null) continue;

                var packet = new PortalFleetPacket
                {
                    Id = Guid.NewGuid().ToString("N"),
                    SourceWorld = CurrentWorldName(),
                    TargetWorld = Settings.LinkedTargetWorld,
                    KingdomName = ship.kingdom?.name ?? "Expedition",
                    ArrivalEdge = OppositeEdge(Settings.OutboundEdge),
                    TimestampUtc = DateTime.UtcNow.ToString("o")
                };

                var passengers = new List<Actor>(rawPax);
                foreach (Actor p in passengers)
                {
                    if (p == null || !p.isAlive()) continue;
                    ActorData pData = GetActorData(p);
                    var rec = new PortalUnitRecord
                    {
                        SpeciesId = p.asset?.id ?? "human",
                        Name = p.getName(),
                        Level = pData?.level ?? 1,
                        Health = p.getHealth()
                    };
                    if (pData?.saved_traits != null)
                    {
                        rec.Traits.AddRange(pData.saved_traits);
                    }
                    packet.Units.Add(rec);
                    p.dieAndDestroy(AttackType.None);
                }

                if (packet.Units.Count > 0)
                {
                    queue.Add(packet);
                    FleetsSent++;
                    ship.dieAndDestroy(AttackType.None);
                    Debug.Log($"[LinkedContinents] Dispatched fleet of {packet.Units.Count} from {packet.KingdomName} -> {packet.TargetWorld}");
                }
            }

            WriteQueue(queue);
        }

        public void LaunchManualExpedition()
        {
            var world = MapBox.instance;
            if (world?.kingdoms == null || world.units?.units_only_alive == null) return;

            // Gather up to 12 soldiers from the strongest kingdom to dispatch immediately
            Kingdom top = null;
            var kingdomsSnapshot = new List<Kingdom>(world.kingdoms);
            for (int i = 0; i < kingdomsSnapshot.Count; i++)
            {
                Kingdom k = kingdomsSnapshot[i];
                if (k != null && k.isCiv() && k.isAlive())
                {
                    if (top == null || k.getPopulationPeople() > top.getPopulationPeople())
                        top = k;
                }
            }
            if (top == null) return;

            var packet = new PortalFleetPacket
            {
                Id = Guid.NewGuid().ToString("N"),
                SourceWorld = CurrentWorldName(),
                TargetWorld = Settings.LinkedTargetWorld,
                KingdomName = top.name,
                ArrivalEdge = OppositeEdge(Settings.OutboundEdge),
                TimestampUtc = DateTime.UtcNow.ToString("o")
            };

            List<Actor> alive = world.units.units_only_alive;
            var picked = new List<Actor>();
            for (int i = 0; i < alive.Count && picked.Count < 12; i++)
            {
                Actor u = alive[i];
                if (u != null && u.isAlive() && u.kingdom == top && u.asset != null && !u.asset.is_boat && u.army != null
                    && !u.isKing() && !u.isCityLeader() && !u.is_army_captain && !u.isFavorite())
                {
                    picked.Add(u);
                }
            }

            foreach (Actor u in picked)
            {
                ActorData uData = GetActorData(u);
                var rec = new PortalUnitRecord
                {
                    SpeciesId = u.asset?.id ?? "human",
                    Name = u.getName(),
                    Level = uData?.level ?? 1,
                    Health = u.getHealth()
                };
                if (uData?.saved_traits != null) rec.Traits.AddRange(uData.saved_traits);
                packet.Units.Add(rec);
                u.dieAndDestroy(AttackType.None);
            }

            if (packet.Units.Count > 0)
            {
                var queue = ReadQueue();
                queue.Add(packet);
                WriteQueue(queue);
                FleetsSent++;
                Debug.Log($"[LinkedContinents] Manual expedition: {packet.Units.Count} soldiers from {top.name} -> {Settings.LinkedTargetWorld}");
            }
        }

        public void ReceiveIncomingFleets()
        {
            var world = MapBox.instance;
            if (world?.units == null || MapBox.width <= 0) return;

            string cur = CurrentWorldName();
            var queue = ReadQueue();
            var remaining = new List<PortalFleetPacket>();
            bool changed = false;

            foreach (var packet in queue)
            {
                bool matches = string.Equals(packet.TargetWorld, cur, StringComparison.OrdinalIgnoreCase)
                               || string.IsNullOrEmpty(packet.TargetWorld);
                if (!matches)
                {
                    remaining.Add(packet);
                    continue;
                }

                WorldTile landing = FindLandingTile(packet.ArrivalEdge);
                if (landing == null)
                {
                    remaining.Add(packet);
                    continue;
                }

                Kingdom matchedKingdom = FindKingdomByName(packet.KingdomName);

                foreach (var rec in packet.Units)
                {
                    string species = string.IsNullOrEmpty(rec.SpeciesId) ? "human" : rec.SpeciesId;
                    if (AssetManager.actor_library != null && !AssetManager.actor_library.has(species))
                    {
                        species = "human";
                    }
                    Actor spawned = world.units.spawnNewUnit(species, landing);
                    if (spawned == null) continue;

                    if (!string.IsNullOrEmpty(rec.Name))
                    {
                        spawned.setName(rec.Name);
                    }
                    if (matchedKingdom != null && matchedKingdom.isAlive() && SetKingdomMethod != null)
                    {
                        SetKingdomMethod.Invoke(spawned, new object[] { matchedKingdom });
                    }
                    if (rec.Traits != null && AssetManager.traits != null)
                    {
                        foreach (string tr in rec.Traits)
                        {
                            if (!string.IsNullOrEmpty(tr) && AssetManager.traits.has(tr))
                            {
                                spawned.addTrait(tr);
                            }
                        }
                    }
                    RestoreLevelAndHealth(spawned, rec);
                }

                FleetsReceived++;
                changed = true;
                Debug.Log($"[LinkedContinents] Landed {packet.Units.Count} expedition units from {packet.SourceWorld} ({packet.KingdomName}) at ({landing.x},{landing.y})");
            }

            if (changed)
            {
                WriteQueue(remaining);
            }
        }

        /// <summary>
        /// A unit arrives as experienced and as hurt as it left: its level comes back (up to what its
        /// species can reach), its stats are refreshed with the traits it brought, then its health
        /// is set to what it had at departure (never above its new maximum).
        /// </summary>
        // not public in the game's assembly
        private static readonly System.Reflection.MethodInfo MaxLevelMethod = HarmonyLib.AccessTools.Method(typeof(Actor), "getMaxPossibleLevel", Type.EmptyTypes);
        private static readonly System.Reflection.MethodInfo UpdateStatsMethod = HarmonyLib.AccessTools.Method(typeof(Actor), "updateStats", Type.EmptyTypes);

        private static void RestoreLevelAndHealth(Actor unit, PortalUnitRecord rec)
        {
            if (unit == null || rec == null) return;
            try
            {
                ActorData data = GetActorData(unit);
                if (data != null && rec.Level > 1)
                {
                    int max = MaxLevelMethod?.Invoke(unit, null) is int m ? Math.Max(1, m) : rec.Level;
                    data.level = Math.Min(rec.Level, max);
                }
                unit.setStatsDirty();
                UpdateStatsMethod?.Invoke(unit, null);
                if (rec.Health > 0) unit.setHealth(rec.Health, true);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LinkedContinents] Couldn't restore level/health of an arriving unit: {e.Message}");
            }
        }

        private static Kingdom FindKingdomByName(string name)
        {
            if (string.IsNullOrEmpty(name) || MapBox.instance?.kingdoms == null) return null;
            var kingdomsSnapshot = new List<Kingdom>(MapBox.instance.kingdoms);
            for (int i = 0; i < kingdomsSnapshot.Count; i++)
            {
                Kingdom k = kingdomsSnapshot[i];
                if (k != null && k.isCiv() && k.isAlive() && string.Equals(k.name, name, StringComparison.OrdinalIgnoreCase))
                    return k;
            }
            return null;
        }

        private static WorldTile FindLandingTile(OceanEdge edge)
        {
            var world = MapBox.instance;
            if (world == null) return null;

            int w = MapBox.width;
            int h = MapBox.height;

            // Scan inward from the arrival ocean edge to find the first solid ground tile
            for (int depth = 2; depth < Math.Min(w, h) / 2; depth += 2)
            {
                for (int step = 0; step < 32; step++)
                {
                    int x, y;
                    float frac = (step + 0.5f) / 32f;
                    switch (edge)
                    {
                        case OceanEdge.West:
                            x = Math.Min(w - 2, depth);
                            y = Mathf.Clamp((int)(frac * h), 2, h - 2);
                            break;
                        case OceanEdge.East:
                            x = Math.Max(1, w - 1 - depth);
                            y = Mathf.Clamp((int)(frac * h), 2, h - 2);
                            break;
                        case OceanEdge.South:
                            x = Mathf.Clamp((int)(frac * w), 2, w - 2);
                            y = Math.Min(h - 2, depth);
                            break;
                        default:
                            x = Mathf.Clamp((int)(frac * w), 2, w - 2);
                            y = Math.Max(1, h - 1 - depth);
                            break;
                    }

                    WorldTile tile = world.GetTile(x, y);
                    if (tile != null && tile.Type != null && !tile.Type.liquid && tile.Type.ground)
                    {
                        return tile;
                    }
                }
            }
            return world.GetTile(w / 2, h / 2);
        }

        private void DrawPanelGui()
        {
            if (!_showHud || Settings == null) return;
            GameUiStyle.BeginFrame();
            _windowRect = GameUiStyle.Window(941206, _windowRect, DrawHud, "LinkedContinents: Portal", GameUiStyle.WindowStyle);
            GameUiStyle.DrawTooltip(949005);
        }

        private void DrawHud(int id)
        {
            GameUiStyle.DrawCloseButton(_windowRect, ToggleHud);
            GameUiStyle.Label($"World: {CurrentWorldName()}", "Current Save World|The name of your currently loaded WorldBox save used to route incoming cross-world fleets.", isHeader: true);
            GameUiStyle.Label($"Sent: {FleetsSent}  |  Landed: {FleetsReceived}  |  Incoming: {_pendingIncoming}", "Portal Traffic|Expedition fleets dispatched from this world, landed here, and currently waiting in portal_queue.json.");
            GUILayout.Space(6);

            GameUiStyle.Label("Target Linked Continent Name:", "Destination World Name|Type the exact world name of another WorldBox save (or leave blank to land in the next save you open).");
            string typedTarget = GUILayout.TextField(Settings.LinkedTargetWorld ?? "", 64, GameUiStyle.TextFieldStyle);
            if (typedTarget != (Settings.LinkedTargetWorld ?? ""))
            {
                Settings.LinkedTargetWorld = typedTarget;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.Button(
                $"Outbound Ocean Edge: {Settings.OutboundEdge}",
                "Outbound Map Edge|Boats carrying troops that sail past this map border are queued and arrive on the opposite coast of the linked world."))
            {
                Settings.OutboundEdge = (OceanEdge)(((int)Settings.OutboundEdge + 1) % 4);
                Settings.Save(_declare.FolderPath);
            }

            if (Settings.AutoEdgeTransfers && !HasDistinctTarget())
            {
                GameUiStyle.Subtle("Auto transfers wait until the target is another world's name.");
            }
            if (GameUiStyle.ToggleButton(
                $"Auto Edge Transfers: {(Settings.AutoEdgeTransfers ? "ON" : "OFF")}",
                Settings.AutoEdgeTransfers,
                "Automatic Ocean Portal|Kingdom boats with passengers that reach the outbound edge leave this world (boat and passengers are removed here) and land in the target world the next time you open it. Boats carrying kings, leaders, captains or favorites stay.|Needs a target world other than this one"))
            {
                Settings.AutoEdgeTransfers = !Settings.AutoEdgeTransfers;
                Settings.Save(_declare.FolderPath);
            }

            if (GameUiStyle.Button(
                "Dispatch Expedition Force (12 Soldiers)",
                "Send Manual Expedition|Immediately selects up to 12 soldiers from your strongest kingdom and queues them to invade or reinforce the target save."))
            {
                Settings.Save(_declare.FolderPath);
                LaunchManualExpedition();
            }

            if (GameUiStyle.Button(
                $"Land Incoming Fleets ({_pendingIncoming} waiting)",
                "Receive Waiting Fleets|Spawns all queued expedition units targeting this world along the matching arrival coastline."))
            {
                ReceiveIncomingFleets();
            }

            GameUiStyle.CaptureTooltip();
            GUI.DragWindow();
        }
    }
}
