import { contextBridge, ipcRenderer, type IpcRendererEvent } from 'electron'
import type { AppSettings } from './ipc/appSettings'
import type { UpdaterState } from './ipc/updateCore'
import type { GameStatus } from './ipc/game'
import type { LegacyFinding } from './ipc/legacy'
import type { SlotCard, AutosaveInfo, WorldModel, WorldEdit, SnapshotEntry, SnapshotUsage, SlotsSettings, Chronicle } from './ipc/slotsCore'
import type { GameColor } from './ipc/gameColors'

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
  profiles: (): Promise<Res<{ profiles: { name: string; description: string; builtIn: boolean }[]; bindings: Record<string, string> }>> => ipcRenderer.invoke('slots:profiles'),
  bindProfile: (slot: number, name: string | null): Promise<Res<{ bindings: Record<string, string> }>> => ipcRenderer.invoke('slots:bindProfile', slot, name),
  applyProfile: (slot: number): Promise<Res<{ profile: string | null; changed: number; installed: number; missing: string[] }>> => ipcRenderer.invoke('slots:applyProfile', slot),
  chronicle: (worldName: string): Promise<Res<{ chronicle: Chronicle | null }>> => ipcRenderer.invoke('slots:chronicle', worldName),
  colors: (): Promise<Res<{ colors: GameColor[] | null }>> => ipcRenderer.invoke('slots:colors'),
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

  slots: slotsApi,

  diagnostics: {
    copy: (): Promise<boolean> => ipcRenderer.invoke('diagnostics:copy'),
    reportError: (where: string, message: string) => ipcRenderer.send('diagnostics:reportError', where, message),
  },
}

export type ElectronAPI = typeof api

contextBridge.exposeInMainWorld('electronAPI', api)
