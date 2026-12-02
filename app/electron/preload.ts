import { contextBridge, ipcRenderer, type IpcRendererEvent } from 'electron'
import type { AppSettings } from './ipc/appSettings'
import type { UpdaterState } from './ipc/updateCore'
import type { GameStatus } from './ipc/game'
import type { LegacyFinding } from './ipc/legacy'
import type { MapDocument, MapSource, OpenChoices, PickedFile, SaveRequest, SaveResult, SaveTarget, StitchPreview, StitchRequest } from './ipc/mapEditorTypes'
import type { Catalog } from './ipc/mapEditorCore'
import type { SlotCard, AutosaveInfo, WorldModel, WorldEdit, SnapshotEntry, SnapshotUsage, SlotsSettings, Chronicle } from './ipc/slotsCore'
import type { GameColor } from './ipc/gameColors'
import type { SharePreview } from './ipc/share'
import type { WorldHistory } from './ipc/historyCore'
import type { RepairReply, SlotCheck } from './ipc/slotsWorker'
import type { InstallInfo, LastSession } from './ipc/mods'
import type { ModsStatus, ModRow, SetupResult, InstallOutcome, AutoUpdateResult, ModSettingsFile } from './ipc/modsCore'
import type { PresetInfo, PresetPreview, PresetBackupInfo } from './ipc/presetsCore'
import type { Diagnostics, ProfilesState } from '../shared/mods'
import type { CoopSnapshot, MapPush, CoopWho } from './ipc/coop'
import type { HostStatus, ChatLine } from './ipc/coopHost'
import type { GuestStatus } from './ipc/coopGuest'
import type { Catalog as CoopCatalog, GuestLevel } from './ipc/coopCore'

type Result = { success: boolean; message?: string }
export type ModsStatusReply = { game: InstallInfo | null; status: ModsStatus | null; running: boolean; busy: string | null; userData: string }
export type BundledInfo = { folder: string; uid: string; name: string; tier: 'core' | 'expansion'; version: string; description: string }
export type ModListReply = { mods: ModRow[]; pendingArchives: number; profiles: ProfilesState; activeProfile: string | null; bundled: BundledInfo[] } | null

type FileFilter = { name: string; extensions: string[] }

// subscribe to a push from the main process; returns the unsubscribe
function on<T>(channel: string, cb: (payload: T) => void): () => void {
  const listener = (_e: IpcRendererEvent, payload: T) => cb(payload)
  ipcRenderer.on(channel, listener)
  return () => { ipcRenderer.removeListener(channel, listener) }
}

// Save Slots page (ipc/slots.ts). Every write snapshots the slot first. `confirmRunning` says the
// user agreed to write while WorldBox is running (the answer to a { code: 'game-running' } result)
type Fail = { success: false; message: string; code?: string }
type Res<T = object> = ({ success: true } & T) | Fail
export interface SlotsListing {
  dataDir: string
  savesDir: string
  autosavesDir: string
  detected: boolean
  exists: boolean
  slots: SlotCard[]
  autosaves: AutosaveInfo[]
  gameRunning: boolean
  likelyOpen: number | null
  usage: SnapshotUsage
  settings: SlotsSettings
}
const slotsApi = {
  list: (): Promise<Res<SlotsListing>> => ipcRenderer.invoke('slots:list'),
  preview: (kind: 'slot' | 'autosave', key: number | string): Promise<string | null | Fail> => ipcRenderer.invoke('slots:preview', kind, key),
  open: (slot: number): Promise<Res<{ model: WorldModel }>> => ipcRenderer.invoke('slots:open', slot),
  save: (slot: number, edits: WorldEdit[], expectModifiedMs: number, confirmRunning?: boolean): Promise<Res<{ model: WorldModel; done: string[]; snapshot: string | null }>> => ipcRenderer.invoke('slots:save', slot, edits, expectModifiedMs, confirmRunning),
  copy: (from: number, to: number, move: boolean, confirmRunning?: boolean): Promise<Res<{ snapshot: string | null }>> => ipcRenderer.invoke('slots:copy', from, to, move, confirmRunning),
  clear: (slot: number, confirmRunning?: boolean): Promise<Res<{ snapshot: string | null }>> => ipcRenderer.invoke('slots:clear', slot, confirmRunning),
  importWorld: (slot: number, confirmRunning?: boolean): Promise<Res<{ name: string; warnings: number; snapshot: string | null }>> => ipcRenderer.invoke('slots:import', slot, confirmRunning),
  exportWorld: (slot: number): Promise<Res<{ path: string }>> => ipcRenderer.invoke('slots:export', slot),
  restoreAutosave: (id: string, slot: number, confirmRunning?: boolean): Promise<Res<{ snapshot: string | null }>> => ipcRenderer.invoke('slots:restoreAutosave', id, slot, confirmRunning),
  snapshots: (slot?: number): Promise<Res<{ snapshots: SnapshotEntry[]; usage: SnapshotUsage }>> => ipcRenderer.invoke('slots:snapshots', slot),
  snapshotNow: (slot: number): Promise<Res<{ snapshot: string | null }>> => ipcRenderer.invoke('slots:snapshotNow', slot),
  restoreSnapshot: (id: string, slot: number, confirmRunning?: boolean): Promise<Res<{ snapshot: string | null }>> => ipcRenderer.invoke('slots:restoreSnapshot', id, slot, confirmRunning),
  verifySnapshot: (id: string): Promise<Res<{ problems: string[] }>> => ipcRenderer.invoke('slots:verifySnapshot', id),
  deleteSnapshot: (id: string): Promise<Res> => ipcRenderer.invoke('slots:deleteSnapshot', id),
  getSettings: (): Promise<SlotsSettings> => ipcRenderer.invoke('slots:getSettings'),
  setSettings: (patch: Partial<SlotsSettings>): Promise<SlotsSettings> => ipcRenderer.invoke('slots:setSettings', patch),
  pickDataDir: (): Promise<Res<{ dir: string }>> => ipcRenderer.invoke('slots:pickDataDir'),
  chronicle: (worldName: string, worldId = ''): Promise<Res<{ chronicle: Chronicle | null }>> => ipcRenderer.invoke('slots:chronicle', worldName, worldId),
  colors: (): Promise<Res<{ colors: GameColor[] | null }>> => ipcRenderer.invoke('slots:colors'),
  history: (slot: number): Promise<Res<{ history: WorldHistory }>> => ipcRenderer.invoke('slots:history', slot),
  /** What one world (or every slot, with 'all') names that this setup doesn't have */
  check: (slot: number | 'all'): Promise<Res<{ results: SlotCheck[] }>> => ipcRenderer.invoke('slots:check', slot),
  /** Remove that content: in place, or into `target` (a copy) - snapshot first either way */
  repair: (slot: number, target: number, expectModifiedMs: number, confirmRunning = false): Promise<Res<RepairReply>> =>
    ipcRenderer.invoke('slots:repair', slot, target, expectModifiedMs, confirmRunning),
}

// Everything the window can ask the main process for. Each call is a fixed channel with
// checked arguments on the other side; the window gets no Node and no general file access
const api = {
  window: {
    minimize: () => ipcRenderer.send('window:minimize'),
    maximize: () => ipcRenderer.send('window:maximize'),
    close: () => ipcRenderer.send('window:close'),
    isMaximized: (): Promise<boolean> => ipcRenderer.invoke('window:isMaximized'),
    onMaximized: (cb: (maximized: boolean) => void) => on('window:maximized', cb),
  },

  shell: {
    openExternal: (url: string) => ipcRenderer.send('shell:openExternal', url),
    // resolves to '' when opened, otherwise why not
    openPath: (path: string): Promise<string> => ipcRenderer.invoke('shell:openPath', path),
  },

  app: {
    info: (): Promise<{ version: string; platform: string; arch: string; packaged: boolean; userData: string; worldboxData: string }> => ipcRenderer.invoke('app:info'),
  },

  settings: {
    get: (): Promise<AppSettings> => ipcRenderer.invoke('settings:get'),
    set: (patch: Partial<AppSettings>): Promise<AppSettings> => ipcRenderer.invoke('settings:set', patch),
  },

  dialog: {
    openFolder: (): Promise<string | null> => ipcRenderer.invoke('dialog:openFolder'),
    openFile: (filters?: FileFilter[]): Promise<string | null> => ipcRenderer.invoke('dialog:openFile', filters),
    saveFile: (defaultName?: string, filters?: FileFilter[]): Promise<string | null> => ipcRenderer.invoke('dialog:saveFile', defaultName, filters),
  },

  game: {
    status: (): Promise<GameStatus> => ipcRenderer.invoke('game:status'),
    launch: (): Promise<{ success: boolean; message?: string }> => ipcRenderer.invoke('game:launch'),
    pickFolder: (): Promise<{ success: boolean; canceled?: boolean; message?: string; gameDir?: string }> => ipcRenderer.invoke('game:pickFolder'),
    onRunning: (cb: (running: boolean) => void) => on('game:running', cb),
  },

  updater: {
    getVersion: (): Promise<{ version: string }> => ipcRenderer.invoke('updater:getVersion'),
    trust: (): Promise<{ trust: 'signature' | 'checksum' | 'none' }> => ipcRenderer.invoke('updater:trust'),
    state: (): Promise<UpdaterState> => ipcRenderer.invoke('updater:state'),
    check: (): Promise<UpdaterState> => ipcRenderer.invoke('updater:check'),
    download: (): Promise<UpdaterState> => ipcRenderer.invoke('updater:download'),
    restart: (): Promise<{ success: boolean; message?: string }> => ipcRenderer.invoke('updater:restart'),
    openReleasePage: (url?: string) => ipcRenderer.invoke('updater:openReleasePage', url),
    onState: (cb: (state: UpdaterState) => void) => on('updater:state', cb),
  },

  legacy: {
    detect: (removeCode?: boolean): Promise<{ finding: LegacyFinding; steps: string[]; handled: string | null } | null> => ipcRenderer.invoke('legacy:detect', removeCode),
    cleanup: (removeCode?: boolean): Promise<{ success: boolean; message?: string; done?: string[]; failed?: string[] }> => ipcRenderer.invoke('legacy:cleanup', removeCode),
    dismiss: (): Promise<boolean> => ipcRenderer.invoke('legacy:dismiss'),
  },

  map: {
    catalog: (): Promise<Catalog> => ipcRenderer.invoke('map:catalog'),
    choices: (): Promise<OpenChoices> => ipcRenderer.invoke('map:choices'),
    pickFile: (): Promise<PickedFile | null> => ipcRenderer.invoke('map:pickFile'),
    open: (source: MapSource): Promise<MapDocument> => ipcRenderer.invoke('map:open', source),
    close: (): Promise<void> => ipcRenderer.invoke('map:close'),
    save: (req: SaveRequest): Promise<SaveResult> => ipcRenderer.invoke('map:save', req),
    stitch: (req: StitchRequest): Promise<StitchPreview> => ipcRenderer.invoke('map:stitch', req),
    openStitched: (): Promise<MapDocument> => ipcRenderer.invoke('map:openStitched'),
    saveStitched: (target: SaveTarget, name: string, confirmRunning?: boolean): Promise<SaveResult> => ipcRenderer.invoke('map:saveStitched', target, name, confirmRunning),
  },

  slots: slotsApi,

  share: {
    exportWorld: (slot: number): Promise<Res<{ path: string; name: string }>> => ipcRenderer.invoke('share:export', slot),
    pick: (): Promise<Res<SharePreview>> => ipcRenderer.invoke('share:pick'),
    importWorld: (token: string, slot: number, confirmRunning: boolean, useMods: boolean): Promise<Res<{ name: string; profile?: string; snapshot: string | null }>> => ipcRenderer.invoke('share:import', token, slot, confirmRunning, useMods),
  },

  mods: {
    status: (opts?: { refresh?: boolean; checkOnline?: boolean }): Promise<ModsStatusReply> => ipcRenderer.invoke('mods:status', opts),
    list: (): Promise<ModListReply> => ipcRenderer.invoke('mods:list'),
    setEnabled: (changes: { uid: string; enabled: boolean }[]): Promise<Result & { changed?: string[] }> => ipcRenderer.invoke('mods:setEnabled', changes),
    setup: (): Promise<SetupResult> => ipcRenderer.invoke('mods:setup'),
    installNml: (): Promise<Result> => ipcRenderer.invoke('mods:installNml'),
    restoreNml: (): Promise<Result> => ipcRenderer.invoke('mods:restoreNml'),
    migrateLegacy: (): Promise<Result & { moved?: string[]; conflicts?: string[] }> => ipcRenderer.invoke('mods:migrateLegacy'),
    // folders null = update every suite mod whose files differ from the app's copy
    installSuite: (folders: string[] | null, enable?: boolean): Promise<Result & { results?: InstallOutcome[] }> => ipcRenderer.invoke('mods:installSuite', folders, enable),
    uninstallSuite: (uid: string): Promise<Result & { archivedTo?: string }> => ipcRenderer.invoke('mods:uninstallSuite', uid),
    applyProfile: (name: string): Promise<Result & { enabled?: string[]; disabled?: string[]; installed?: string[]; missing?: string[] }> => ipcRenderer.invoke('mods:profiles:apply', name),
    saveProfile: (name: string): Promise<Result> => ipcRenderer.invoke('mods:profiles:save', name),
    deleteProfile: (name: string): Promise<Result> => ipcRenderer.invoke('mods:profiles:delete', name),
    bindWorld: (worldKey: string, name: string | null): Promise<Result> => ipcRenderer.invoke('mods:profiles:bindWorld', worldKey, name),
    importLegacyProfiles: (): Promise<Result & { profiles?: string[]; worlds?: number; unresolved?: string[] }> => ipcRenderer.invoke('mods:profiles:importLegacy'),
    getSettings: (uid: string): Promise<{ files: ModSettingsFile[]; keyCodes: { name: string; value: number }[] } | null> => ipcRenderer.invoke('mods:settings:get', uid),
    saveSettings: (uid: string, fileName: string, values: Record<string, unknown>, reset?: boolean): Promise<Result & { errors?: Record<string, string>; values?: Record<string, unknown> }> => ipcRenderer.invoke('mods:settings:save', uid, fileName, values, reset),
    diagnostics: (): Promise<{ diag: Diagnostics; report: string; logExists: boolean; session: LastSession | null }> => ipcRenderer.invoke('mods:diagnostics'),
    copyDiagnostics: (): Promise<boolean> => ipcRenderer.invoke('mods:diagnostics:copy'),
    watchLog: (on: boolean): Promise<boolean> => ipcRenderer.invoke('mods:diagnostics:watch', on),
    experimentalSeen: (): Promise<boolean> => ipcRenderer.invoke('mods:experimentalSeen'),
    listPresets: (): Promise<{ presets: PresetInfo[]; lastApplied: PresetBackupInfo | null }> => ipcRenderer.invoke('mods:presets:list'),
    previewPreset: (id: string): Promise<PresetPreview | null> => ipcRenderer.invoke('mods:presets:preview', id),
    applyPreset: (id: string): Promise<Result & { changed?: number; skipped?: string[] }> => ipcRenderer.invoke('mods:presets:apply', id),
    undoPreset: (): Promise<Result> => ipcRenderer.invoke('mods:presets:undo'),
    onBusy: (cb: (label: string | null) => void) => on('mods:busy', cb),
    onChanged: (cb: () => void) => on('mods:changed', cb),
    onProgress: (cb: (label: string) => void) => on('mods:progress', cb),
    onLogChanged: (cb: () => void) => on('mods:logChanged', cb),
    onAutoUpdated: (cb: (res: AutoUpdateResult) => void) => on('mods:autoUpdated', cb),
  },

  coop: {
    snapshot: (): Promise<CoopSnapshot> => ipcRenderer.invoke('coop:snapshot'),
    world: (who: CoopWho): Promise<{ maps: MapPush[]; state: Record<string, unknown> | null; catalog: CoopCatalog | null }> => ipcRenderer.invoke('coop:world', who),
    setName: (name: string): Promise<string> => ipcRenderer.invoke('coop:setName', name),
    host: {
      start: (opts: { port: number; internet: boolean; level: GuestLevel }): Promise<HostStatus> => ipcRenderer.invoke('coop:host:start', opts),
      stop: (): Promise<HostStatus> => ipcRenderer.invoke('coop:host:stop'),
      newInvite: (): Promise<HostStatus> => ipcRenderer.invoke('coop:host:newInvite'),
      copyInvite: (): Promise<boolean> => ipcRenderer.invoke('coop:host:copyInvite'),
      setLevel: (id: string, level: GuestLevel): Promise<HostStatus> => ipcRenderer.invoke('coop:host:setLevel', id, level),
      setDefaultLevel: (level: GuestLevel): Promise<HostStatus> => ipcRenderer.invoke('coop:host:setDefaultLevel', level),
      kick: (id: string): Promise<HostStatus> => ipcRenderer.invoke('coop:host:kick', id),
      chat: (text: string): Promise<void> => ipcRenderer.invoke('coop:host:chat', text),
      preview: (on: boolean): Promise<void> => ipcRenderer.invoke('coop:host:preview', on),
    },
    guest: {
      join: (code: string, name: string): Promise<GuestStatus> => ipcRenderer.invoke('coop:guest:join', code, name),
      leave: (): Promise<GuestStatus> => ipcRenderer.invoke('coop:guest:leave'),
      act: (power: string, x: number, y: number, size: number, first: boolean) => ipcRenderer.send('coop:guest:act', power, x, y, size, first),
      cursor: (x: number, y: number) => ipcRenderer.send('coop:guest:cursor', x, y),
      pause: (on: boolean) => ipcRenderer.send('coop:guest:pause', on),
      chat: (text: string): Promise<void> => ipcRenderer.invoke('coop:guest:chat', text),
    },
    onHost: (cb: (s: HostStatus) => void) => on('coop:host', cb),
    onGuest: (cb: (s: GuestStatus) => void) => on('coop:guest', cb),
    onMap: (cb: (m: MapPush) => void) => on('coop:map', cb),
    onState: (cb: (m: { who: CoopWho; state: Record<string, unknown> }) => void) => on('coop:state', cb),
    onHello: (cb: (m: { who: CoopWho; catalog: CoopCatalog | null }) => void) => on('coop:hello', cb),
    onChat: (cb: (m: { who: CoopWho; line: ChatLine & { activity?: boolean } }) => void) => on('coop:chat', cb),
    onCursors: (cb: (m: { list: { id: string; name: string; color: string; x: number; y: number }[] }) => void) => on('coop:cursors', cb),
    onAck: (cb: (m: { seq: number; ok: boolean; error?: string }) => void) => on('coop:ack', cb),
  },

  diagnostics: {
    copy: (): Promise<boolean> => ipcRenderer.invoke('diagnostics:copy'),
    reportError: (where: string, message: string) => ipcRenderer.send('diagnostics:reportError', where, message),
  },
}

export type ElectronAPI = typeof api

contextBridge.exposeInMainWorld('electronAPI', api)
