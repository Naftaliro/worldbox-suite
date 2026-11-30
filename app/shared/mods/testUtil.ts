// Helpers for the mods tests (not a test file itself)
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'fs'
import os from 'os'
import path from 'path'
import { layoutFromRoot, type GameInstall } from './detect'
import type { Host, Platform } from './host'

export const REPO_ROOT = path.resolve(__dirname, '..', '..', '..')
export const FIXTURES = path.join(__dirname, '__fixtures__')
export const REAL_GAME = 'C:\\Program Files (x86)\\Steam\\steamapps\\common\\worldbox'

const made: string[] = []

export function tempDir(prefix = 'wbmods-'): string {
  const d = mkdtempSync(path.join(os.tmpdir(), prefix))
  made.push(d)
  return d
}

export function cleanupTemp(): void {
  for (const d of made.splice(0)) rmSync(d, { recursive: true, force: true })
}

export function write(p: string, content: string | Buffer): void {
  mkdirSync(path.dirname(p), { recursive: true })
  writeFileSync(p, content)
}

export function fakeHost(over: Partial<Host> & { platform: Platform; home: string }): Host {
  return {
    env: {},
    readRegistry: async () => null,
    isGameRunning: async () => false,
    ...over,
  }
}

/** A fake Steam library with WorldBox in it. Returns the game layout. */
/** The Platform this test run is on, so fake installs on the real file system use real paths. */
export function hostPlatform(): Platform {
  return process.platform === 'win32' || process.platform === 'darwin' ? process.platform : 'linux'
}

export function makeGame(library: string, platform: Platform = hostPlatform()): GameInstall {
  const root = path.join(library, 'steamapps', 'common', 'worldbox')
  const g = layoutFromRoot(platform, root)
  // layoutFromRoot uses posix joins for non-Windows; normalize for the real fs on this machine
  const norm = (p: string) => path.normalize(p)
  const install = Object.fromEntries(Object.entries(g).map(([k, v]) => [k, typeof v === 'string' && k !== 'platform' ? norm(v) : v])) as unknown as GameInstall
  mkdirSync(install.nativeModsDir, { recursive: true })
  mkdirSync(install.modsDir, { recursive: true })
  return install
}

export function modJson(name: string, extra: Record<string, unknown> = {}): string {
  return JSON.stringify({ name, author: 'tester', version: '1.0.0', description: `${name} mod`, ...extra }, null, 2)
}

export function addMod(dir: string, name: string, extra: Record<string, unknown> = {}): string {
  write(path.join(dir, 'mod.json'), modJson(name, extra))
  write(path.join(dir, 'Code', 'Main.cs'), `namespace ${name} { class Main {} }`)
  return dir
}
