// Co-op for the window: hosting (CoopHost in the game + Studio's server) and joining a friend.
import { ipcMain, BrowserWindow, clipboard } from 'electron'
import os from 'os'
import path from 'path'
import { loadSettings, saveSettings } from './appSettings'
import { isGameRunning, onGameRunningChange } from './game'
import { modsConfigDir } from './mods'
import { CoopHost, readBridgeInfo, type HostStatus } from './coopHost'
import { CoopGuest, type GuestStatus } from './coopGuest'
import { DEFAULT_HOST_PORT, type GuestLevel, type MapLayer, type MapUpdate } from './coopCore'
import { UpnpPortOpener } from './upnp'

const BRIDGE_UID = 'DEV_3HZ_WORLDBOX_COOPHOST'

let host: CoopHost
const guest = new CoopGuest()

export type CoopWho = 'host' | 'guest'
export interface MapPush { who: CoopWho; layer: number; w: number; h: number; blocks: { x: number; y: number; w: number; h: number; rgba: Uint8Array }[] }
export interface CoopSnapshot {
  host: HostStatus
  guest: GuestStatus
  name: string
  prefs: { port: number; internet: boolean; level: GuestLevel }
}

const level = (v: unknown): GuestLevel | null => (v === 'watch' || v === 'build' || v === 'all' ? v : null)
const displayName = () => (loadSettings().coopName || os.userInfo().username || 'Host').slice(0, 24)

function layersPush(who: CoopWho, layers: (MapLayer | null)[]): MapPush[] {
  return layers.flatMap((L, i) => (L ? [{ who, layer: i, w: L.w, h: L.h, blocks: [{ x: 0, y: 0, w: L.w, h: L.h, rgba: new Uint8Array(L.rgba) }] }] : []))
}

function toPush(who: CoopWho, u: MapUpdate): MapPush {
  return { who, layer: u.layer, w: u.w, h: u.h, blocks: u.blocks.map(b => ({ x: b.x, y: b.y, w: b.w, h: b.h, rgba: new Uint8Array(b.rgba) })) }
}

/** Keep the link to the game up while it runs (the game writes a fresh token every start). */
async function linkGame() {
  if (host.bridge.connected) return
  if (!(await isGameRunning().catch(() => false))) return
  const dir = await modsConfigDir()
  if (!dir) return
  const info = await readBridgeInfo(path.join(dir, BRIDGE_UID, 'coop_bridge.json'))
  if (!info || info.listening === false) return
  if (info.pid) { try { process.kill(info.pid, 0) } catch { return } }
  await host.bridge.connect(info)
}

export function setupCoopHandlers(getWindow: () => BrowserWindow | null) {
  const s = loadSettings()
  host = new CoopHost({ port: s.coopPort ?? DEFAULT_HOST_PORT, defaultLevel: s.coopLevel ?? 'build', portOpener: new UpnpPortOpener(), hostName: displayName })
  const send = (channel: string, payload: unknown) => {
    const w = getWindow()
    if (w && !w.isDestroyed()) w.webContents.send(channel, payload)
  }

  host.on('status', st => send('coop:host', st))
  host.on('map', (u: MapUpdate) => send('coop:map', toPush('host', u)))
  let lastHostState = 0
  host.on('state', st => { const now = Date.now(); if (now - lastHostState > 300) { lastHostState = now; send('coop:state', { who: 'host', state: st }) } })
  host.on('hello', () => send('coop:hello', { who: 'host', catalog: host.getCatalog() }))
  host.on('chat', line => send('coop:chat', { who: 'host', line }))
  host.on('activity', line => send('coop:chat', { who: 'host', line: { ...line, activity: true } }))

  guest.on('status', st => send('coop:guest', st))
  guest.on('map', (u: MapUpdate) => send('coop:map', toPush('guest', u)))
  guest.on('state', st => send('coop:state', { who: 'guest', state: st }))
  guest.on('hello', () => send('coop:hello', { who: 'guest', catalog: guest.catalog }))
  guest.on('chat', line => send('coop:chat', { who: 'guest', line }))
  guest.on('cursors', m => send('coop:cursors', m))
  guest.on('ack', m => send('coop:ack', m))

  setInterval(() => void linkGame(), 3000).unref?.()
  onGameRunningChange(r => { if (r) setTimeout(() => void linkGame(), 4000) })
  void linkGame()

  ipcMain.handle('coop:snapshot', async (): Promise<CoopSnapshot> => {
    const st = loadSettings()
    return {
      host: host.getStatus(), guest: guest.status, name: displayName(),
      prefs: { port: st.coopPort ?? DEFAULT_HOST_PORT, internet: !!st.coopInternet, level: st.coopLevel ?? 'build' },
    }
  })
  // the whole picture and the latest state, for a page that just opened
  ipcMain.handle('coop:world', async (_e, who: unknown) => {
    if (who === 'guest') return { maps: layersPush('guest', guest.layers), state: guest.state, catalog: guest.catalog }
    return { maps: layersPush('host', host.getLayers()), state: host.getState(), catalog: host.getCatalog() }
  })
  ipcMain.handle('coop:setName', async (_e, name: unknown) => {
    const n = String(name ?? '').trim().slice(0, 24)
    saveSettings({ coopName: n || undefined })
    return displayName()
  })

  ipcMain.handle('coop:host:start', async (_e, opts: unknown) => {
    const o = (opts ?? {}) as { port?: unknown; internet?: unknown; level?: unknown }
    const port = Number(o.port)
    const p = Number.isInteger(port) && port >= 1024 && port <= 65535 ? port : DEFAULT_HOST_PORT
    const internet = o.internet === true
    const lv = level(o.level) ?? 'build'
    saveSettings({ coopPort: p, coopInternet: internet, coopLevel: lv })
    await linkGame()
    return host.start({ port: p, internet, defaultLevel: lv })
  })
  ipcMain.handle('coop:host:stop', async () => { await host.stop(); return host.getStatus() })
  ipcMain.handle('coop:host:newInvite', async () => { host.newInvite(); return host.getStatus() })
  ipcMain.handle('coop:host:copyInvite', async () => {
    const code = host.getStatus().invite
    if (code) clipboard.writeText(code)
    return !!code
  })
  ipcMain.handle('coop:host:setLevel', async (_e, id: unknown, lv: unknown) => {
    const l = level(lv)
    if (typeof id === 'string' && l) host.setLevel(id, l)
    return host.getStatus()
  })
  ipcMain.handle('coop:host:setDefaultLevel', async (_e, lv: unknown) => {
    const l = level(lv)
    if (l) { host.setDefaultLevel(l); saveSettings({ coopLevel: l }) }
    return host.getStatus()
  })
  ipcMain.handle('coop:host:kick', async (_e, id: unknown) => { if (typeof id === 'string') host.kick(id); return host.getStatus() })
  ipcMain.handle('coop:host:chat', async (_e, text: unknown) => { host.chat(String(text ?? '')) })
  ipcMain.handle('coop:host:preview', async (_e, on: unknown) => { host.setPreview(on === true) })

  ipcMain.handle('coop:guest:join', async (_e, code: unknown, name: unknown) => {
    const n = String(name ?? '').trim().slice(0, 24)
    if (n) saveSettings({ coopName: n })
    return guest.join(String(code ?? ''), n || displayName())
  })
  ipcMain.handle('coop:guest:leave', async () => { guest.leave(); return guest.status })
  ipcMain.on('coop:guest:act', (_e, power: unknown, x: unknown, y: unknown, size: unknown, first: unknown) => {
    if (typeof power === 'string') guest.act(power, Number(x), Number(y), Number(size), first !== false)
  })
  ipcMain.on('coop:guest:cursor', (_e, x: unknown, y: unknown) => guest.cursor(Number(x), Number(y)))
  ipcMain.on('coop:guest:pause', (_e, on: unknown) => guest.pause(on === true))
  ipcMain.handle('coop:guest:chat', async (_e, text: unknown) => { guest.chat(String(text ?? '').slice(0, 300)) })
}

/** Stop hosting and leave cleanly when the app quits (closes the router port too). */
export async function shutdownCoop() {
  try { guest.leave() } catch { /* closing anyway */ }
  try { await host?.stop() } catch { /* closing anyway */ }
}
