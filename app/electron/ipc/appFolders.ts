// The folders the app works with, for the checks in allowedPaths.ts

import { posix, win32 } from 'path'
import type { Platform } from './allowedPaths'

// Where WorldBox (a Unity game by mkarpenko) keeps saves, Player.log and its settings.
// Unity's persistentDataPath on each platform
export function worldboxDataDir(platform: Platform, env: NodeJS.ProcessEnv, home: string): string {
  if (platform === 'win32') {
    const profile = env.USERPROFILE || home
    return win32.join(profile, 'AppData', 'LocalLow', 'mkarpenko', 'WorldBox')
  }
  if (platform === 'darwin') return posix.join(home, 'Library', 'Application Support', 'mkarpenko', 'WorldBox')
  const config = env.XDG_CONFIG_HOME || posix.join(home, '.config')
  return posix.join(config, 'unity3d', 'mkarpenko', 'WorldBox')
}
