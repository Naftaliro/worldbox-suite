// Play button and "is WorldBox running" for the window.
// The game folder is the one picked in Settings, otherwise the one mods.ts found through Steam.

import { ipcMain, shell, dialog, BrowserWindow } from 'electron'
import { execFile, spawn } from 'child_process'
import { existsSync } from 'fs'
import { loadSettings, saveSettings } from './appSettings'
import { STEAM_RUN_URL, looksLikeGameDir, gameExeCandidates, processListCommand, gameRunningIn } from './gameCore'
import { localPath } from './allowedPaths'
import { gameRootFromPicked, type Platform as ModsPlatform } from '../../shared/mods'

export interface GameStatus {
  // the game folder in use, null when none is known yet
  gameDir: string | null
  // where it came from
  source: 'settings' | 'steam' | 'none'
  running: boolean
}

let running = false

// mods.ts tells us what it found through Steam (set up once at startup)
let detected: () => { root: string; source: 'settings' | 'steam' } | null = () => null
export function setDetectedGameProvider(fn: typeof detected) { detected = fn }

// mods.ts waits for the game to close before updating the suite
const runningListeners: ((running: boolean) => void)[] = []
export function onGameRunningChange(cb: (running: boolean) => void) { runningListeners.push(cb) }

// true / false, or null when the process list couldn't be read
function probeGame(): Promise<boolean | null> {
  const { file, args } = processListCommand(process.platform)
  return new Promise((resolve) => {
    execFile(file, args, { windowsHide: true, timeout: 10000, maxBuffer: 8 * 1024 * 1024 }, (err, stdout) => resolve(err ? null : gameRunningIn(String(stdout), process.platform)))
  })
}

// When we can't tell, say it's running: every write to saves or mods is guarded by this,
// and writing under a running game is the thing those guards exist to prevent
export async function isGameRunning(): Promise<boolean> {
  return (await probeGame()) !== false
}

export function currentGameDir(): string | null {
  const dir = loadSettings().gameDir
  if (dir && looksLikeGameDir(dir, process.platform, existsSync)) return dir
  const found = detected()
  return found && looksLikeGameDir(found.root, process.platform, existsSync) ? found.root : null
}

async function status(): Promise<GameStatus> {
  const gameDir = currentGameDir()
  // the 4-second poll below owns `running`, so its listeners never miss a change
  const now = await isGameRunning()
  const s = loadSettings().gameDir
  return { gameDir, source: !gameDir ? 'none' : s && gameDir === s ? 'settings' : 'steam', running: now }
}

async function launch(): Promise<{ success: boolean; message?: string }> {
  // only a confirmed running game stops Play; a failed check shouldn't lock the player out
  if ((await probeGame()) === true) return { success: false, message: 'WorldBox is already running.' }
  const s = loadSettings()
  if (s.launchVia !== 'exe') {
    try {
      await shell.openExternal(STEAM_RUN_URL)
      return { success: true }
    } catch {
      // no Steam to hand it to: start the game's own program instead, if the folder is known
    }
  }
  const dir = currentGameDir()
  if (!dir) return { success: false, message: s.launchVia === 'exe' ? 'Pick the WorldBox folder in Settings first.' : "Steam didn't start the game, and the WorldBox folder isn't known yet." }
  const exe = gameExeCandidates(dir, process.platform).find(existsSync)
  if (!exe) return { success: false, message: "The game's program isn't in the WorldBox folder." }
  try {
    const child = process.platform === 'darwin'
      ? spawn('open', ['-a', exe], { detached: true, stdio: 'ignore' })
      : spawn(exe, [], { cwd: dir, detached: true, stdio: 'ignore' })
    child.unref()
    return { success: true }
  } catch (err) {
    return { success: false, message: `WorldBox didn't start: ${(err as Error).message}` }
  }
}

export function setupGameHandlers(getWindow: () => BrowserWindow | null) {
  ipcMain.handle('game:status', () => status())
  ipcMain.handle('game:launch', () => launch())
  // pick the game folder by hand; only a folder that really is WorldBox is kept
  ipcMain.handle('game:pickFolder', async () => {
    const win = getWindow()
    const result = win ? await dialog.showOpenDialog(win, { properties: ['openDirectory'], title: 'Pick the WorldBox folder' }) : null
    if (!result || result.canceled || !result.filePaths[0]) return { success: false, canceled: true }
    const pickedDir = localPath(result.filePaths[0])
    // they may pick worldbox_Data, StreamingAssets or Mods instead of the game folder itself
    const dir = pickedDir ? gameRootFromPicked(process.platform as ModsPlatform, pickedDir) : null
    if (!dir || !looksLikeGameDir(dir, process.platform, existsSync)) {
      return { success: false, message: "That folder doesn't look like WorldBox (worldbox_Data isn't in it)." }
    }
    saveSettings({ gameDir: dir })
    return { success: true, gameDir: dir }
  })

  // tell the window when the game starts or stops, so Play and the mod buttons know
  const poll = setInterval(async () => {
    const now = await isGameRunning()
    if (now === running) return
    running = now
    for (const cb of runningListeners) { try { cb(now) } catch { /* a listener's problem */ } }
    const win = getWindow()
    if (win && !win.isDestroyed()) win.webContents.send('game:running', now)
  }, 4000)
  poll.unref?.()
}
