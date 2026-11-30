import { contextBridge, ipcRenderer, type IpcRendererEvent } from 'electron'
import type { AppSettings } from './ipc/appSettings'
import type { UpdaterState } from './ipc/updateCore'
import type { GameStatus } from './ipc/game'
import type { LegacyFinding } from './ipc/legacy'
import type { MapDocument, MapSource, OpenChoices, PickedFile, SaveRequest, SaveResult, SaveTarget, StitchPreview, StitchRequest } from './ipc/mapEditorTypes'
import type { Catalog } from './ipc/mapEditorCore'

type FileFilter = { name: string; extensions: string[] }

// subscribe to a push from the main process; returns the unsubscribe
function on<T>(channel: string, cb: (payload: T) => void): () => void {
  const listener = (_e: IpcRendererEvent, payload: T) => cb(payload)
  ipcRenderer.on(channel, listener)
  return () => { ipcRenderer.removeListener(channel, listener) }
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

  map: {
    catalog: (): Promise<Catalog> => ipcRenderer.invoke('map:catalog'),
    choices: (): Promise<OpenChoices> => ipcRenderer.invoke('map:choices'),
    pickFile: (): Promise<PickedFile | null> => ipcRenderer.invoke('map:pickFile'),
    open: (source: MapSource): Promise<MapDocument> => ipcRenderer.invoke('map:open', source),
    close: (): Promise<void> => ipcRenderer.invoke('map:close'),
    save: (req: SaveRequest): Promise<SaveResult> => ipcRenderer.invoke('map:save', req),
    stitch: (req: StitchRequest): Promise<StitchPreview> => ipcRenderer.invoke('map:stitch', req),
    openStitched: (): Promise<MapDocument> => ipcRenderer.invoke('map:openStitched'),
    saveStitched: (target: SaveTarget, name: string): Promise<SaveResult> => ipcRenderer.invoke('map:saveStitched', target, name),
  },

  diagnostics: {
    copy: (): Promise<boolean> => ipcRenderer.invoke('diagnostics:copy'),
    reportError: (where: string, message: string) => ipcRenderer.send('diagnostics:reportError', where, message),
  },
}

export type ElectronAPI = typeof api

contextBridge.exposeInMainWorld('electronAPI', api)
