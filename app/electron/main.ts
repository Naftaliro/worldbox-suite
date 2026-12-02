import { app, BrowserWindow, ipcMain, dialog, shell, session } from 'electron'
import { join } from 'path'
import os from 'os'
import { pathToFileURL } from 'url'
import { setupAppSettingsHandlers } from './ipc/appSettings'
import { setupUpdaterHandlers } from './ipc/updater'
import { setupGameHandlers, currentGameDir } from './ipc/game'
import { setupLegacyHandlers } from './ipc/legacyIpc'
import { setupDiagnosticsHandlers } from './ipc/diagnostics'
import { setupModsHandlers } from './ipc/mods'
import { allowedFolder, PickedPaths } from './ipc/allowedPaths'
import { worldboxDataDir } from './ipc/appFolders'
import { lockDownSession } from './ipc/session'
import { setupMapEditorHandlers } from './ipc/mapEditor'
import { setupSlotsHandlers } from './ipc/slots'
import { setupShareHandlers } from './ipc/share'
import { setupCoopHandlers, shutdownCoop } from './ipc/coop'

// vite-plugin-electron passes the dev server address when running `npm run dev`
const devServerUrl = process.env.VITE_DEV_SERVER_URL

// Development and testing only: keep the app's settings somewhere else (a throwaway folder),
// so a test run never touches a real profile. Ignored by the packaged app
if (!app.isPackaged && process.env.WORLDBOX_STUDIO_USER_DATA) app.setPath('userData', process.env.WORLDBOX_STUDIO_USER_DATA)

let mainWindow: BrowserWindow | null = null

// One copy of the app at a time: two would both write the same settings and save slots.
// Electron hands the second launch to the first copy, which comes to the front
const firstInstance = app.requestSingleInstanceLock()
if (!firstInstance) app.quit()
app.on('second-instance', () => {
  if (!mainWindow) return
  if (mainWindow.isMinimized()) mainWindow.restore()
  mainWindow.show()
  mainWindow.focus()
})

// the packaged app's one page, the only thing its window may load
const appPage = pathToFileURL(join(__dirname, '../dist/index.html')).href

// same file, ignoring #hash and ?query (Windows and macOS paths aren't case sensitive)
function samePage(a: string, b: string): boolean {
  try {
    const strip = (u: string) => { const x = new URL(u); return `${x.protocol}//${x.host}${decodeURIComponent(x.pathname)}`.toLowerCase() }
    return strip(a) === strip(b)
  } catch {
    return false
  }
}

const isWebLink = (url: string) => /^https:\/\//i.test(url)

function createWindow() {
  mainWindow = new BrowserWindow({
    width: 1280,
    height: 800,
    minWidth: 1024,
    minHeight: 640,
    // macOS keeps its own traffic lights; Windows and Linux get the app's title bar buttons
    frame: process.platform === 'darwin',
    titleBarStyle: process.platform === 'darwin' ? 'hiddenInset' : 'hidden',
    backgroundColor: '#1e1e2e', // Catppuccin Mocha Base
    show: false,
    webPreferences: {
      preload: join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      webviewTag: false,
      spellcheck: false,
    },
    icon: join(__dirname, '../build/icon.png'),
  })
  mainWindow.once('ready-to-show', () => mainWindow?.show())

  if (devServerUrl) {
    void mainWindow.loadURL(devServerUrl)
    mainWindow.webContents.openDevTools({ mode: 'detach' })
  } else {
    void mainWindow.loadFile(join(__dirname, '../dist/index.html'))
  }

  // The window only ever shows the app. A file dropped on it or a stray link would otherwise
  // replace the app with that page, and the page would keep the app's preload
  mainWindow.webContents.on('will-navigate', (e, url) => {
    if (devServerUrl && url.startsWith(devServerUrl)) return
    if (!devServerUrl && samePage(url, appPage)) return
    e.preventDefault()
    if (isWebLink(url)) void shell.openExternal(url)
  })
  mainWindow.webContents.setWindowOpenHandler(({ url }) => {
    if (isWebLink(url)) void shell.openExternal(url)
    return { action: 'deny' }
  })

  mainWindow.on('maximize', () => mainWindow?.webContents.send('window:maximized', true))
  mainWindow.on('unmaximize', () => mainWindow?.webContents.send('window:maximized', false))
  mainWindow.on('closed', () => { mainWindow = null })
}

// Every page the app makes is its own; nothing else may attach or open
app.on('web-contents-created', (_event, contents) => {
  contents.on('will-attach-webview', e => e.preventDefault())
})

// Folders "Open folder" buttons may show: the app's data, WorldBox's saves and logs, the game
function appFolders(): string[] {
  return [app.getPath('userData'), worldboxDataDir(process.platform, process.env, os.homedir()), currentGameDir()]
    .filter((d): d is string => !!d)
}

// Files and folders the user picked in a dialog this session
const picked = new PickedPaths()

app.whenReady().then(() => {
  // the second copy only had to hand over its command line
  if (!firstInstance) return
  lockDownSession(session.defaultSession)
  createWindow()

  setupDiagnosticsHandlers()
  setupAppSettingsHandlers()
  setupUpdaterHandlers()
  setupGameHandlers(() => mainWindow)
  setupLegacyHandlers()
  setupMapEditorHandlers(() => mainWindow)
  setupSlotsHandlers(() => mainWindow)
  setupShareHandlers(() => mainWindow)
  setupModsHandlers(() => mainWindow)
  setupCoopHandlers(() => mainWindow)

  ipcMain.on('window:minimize', () => mainWindow?.minimize())
  ipcMain.on('window:maximize', () => {
    if (mainWindow?.isMaximized()) mainWindow.unmaximize()
    else mainWindow?.maximize()
  })
  ipcMain.on('window:close', () => mainWindow?.close())
  ipcMain.handle('window:isMaximized', () => !!mainWindow?.isMaximized())

  // links to web pages open in the real browser; nothing else (file:, other app protocols)
  ipcMain.on('shell:openExternal', (_event, url: unknown) => {
    if (typeof url === 'string' && isWebLink(url)) void shell.openExternal(url)
  })

  // Open a folder in the file manager. Only the app's own folders, and never a file:
  // a file would open with whatever program it belongs to
  ipcMain.handle('shell:openPath', async (_event, p: unknown) => {
    const folder = allowedFolder(p, appFolders()) || (picked.insideFolder(p) ? allowedFolder(p, [String(p)]) : null)
    if (!folder) return "That isn't one of the app's folders."
    return shell.openPath(folder)
  })

  ipcMain.handle('app:info', () => ({
    version: app.getVersion(),
    platform: process.platform,
    arch: process.arch,
    packaged: app.isPackaged,
    userData: app.getPath('userData'),
    worldboxData: worldboxDataDir(process.platform, process.env, os.homedir()),
  }))

  ipcMain.handle('dialog:openFolder', async () => {
    if (!mainWindow) return null
    const result = await dialog.showOpenDialog(mainWindow, { properties: ['openDirectory'] })
    if (result.canceled || !result.filePaths[0]) return null
    picked.addFolder(result.filePaths[0])
    return result.filePaths[0]
  })

  ipcMain.handle('dialog:openFile', async (_event, filters?: Electron.FileFilter[]) => {
    if (!mainWindow) return null
    const result = await dialog.showOpenDialog(mainWindow, { properties: ['openFile'], filters: Array.isArray(filters) ? filters : undefined })
    if (result.canceled || !result.filePaths[0]) return null
    picked.addFile(result.filePaths[0])
    return result.filePaths[0]
  })

  ipcMain.handle('dialog:saveFile', async (_event, defaultName?: string, filters?: Electron.FileFilter[]) => {
    if (!mainWindow) return null
    const result = await dialog.showSaveDialog(mainWindow, { defaultPath: typeof defaultName === 'string' ? defaultName : undefined, filters: Array.isArray(filters) ? filters : undefined })
    if (result.canceled || !result.filePath) return null
    picked.addFile(result.filePath)
    return result.filePath
  })

  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow()
  })
})

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit()
})

// hosting co-op: tell guests, and close the router port, before quitting
let coopClosed = false
app.on('before-quit', e => {
  if (coopClosed) return
  e.preventDefault()
  coopClosed = true
  void Promise.race([shutdownCoop(), new Promise(r => setTimeout(r, 2500))]).finally(() => app.quit())
})
