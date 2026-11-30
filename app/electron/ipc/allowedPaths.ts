// Where the window's generic file and folder handlers (shell:openPath, files picked in a
// dialog) are allowed to go. The window only ever needs the app's own folders, the game's
// folder and WorldBox's save folder, so a bug that let a web page script into it still
// couldn't read or replace anything else on the PC, or start a program.
// Works for Windows, macOS and Linux paths; the platform is a parameter so the tests can
// check all three on any machine.

import { win32, posix } from 'path'
import { existsSync, realpathSync, statSync } from 'fs'

export type Platform = NodeJS.Platform

export const pathFor = (platform: Platform) => (platform === 'win32' ? win32 : posix)

// Windows and (by default) macOS don't care about letter case in paths, Linux does
export const caseInsensitive = (platform: Platform) => platform === 'win32' || platform === 'darwin'

// %USERPROFILE%, %APPDATA% and the like (Windows), ~ and $HOME (macOS, Linux)
export function expandEnvVars(p: string, platform: Platform = process.platform, env: NodeJS.ProcessEnv = process.env): string {
  if (platform === 'win32') return p.replace(/%([^%]+)%/g, (_, name) => env[name] || `%${name}%`)
  const home = env.HOME || ''
  let out = p
  if (home && (out === '~' || out.startsWith('~/'))) out = home + out.slice(1)
  return out.replace(/\$(HOME|XDG_CONFIG_HOME|XDG_DATA_HOME)\b/g, (_, name) => env[name] || `$${name}`)
}

/**
 * A full, tidied-up local path, or null for anything that isn't a plain local path.
 * Windows: relative paths, \\server\share (just looking at one sends the PC's login to that
 * server), \\?\ device paths, characters Windows doesn't allow and C:\a.txt:stream are out.
 * macOS/Linux: it has to be absolute, without NUL bytes.
 */
export function localPath(p: unknown, platform: Platform = process.platform, env?: NodeJS.ProcessEnv): string | null {
  if (typeof p !== 'string' || !p || p.length > 1024) return null
  const expanded = expandEnvVars(p, platform, env)
  if (expanded.includes('\0')) return null
  if (platform === 'win32') {
    if (/[<>"|?*]/.test(expanded) || /%[^%]+%/.test(expanded)) return null
    if (!/^[A-Za-z]:[\\/]/.test(expanded)) return null
    if (expanded.indexOf(':', 2) !== -1) return null
    return win32.resolve(expanded)
  }
  if (!expanded.startsWith('/') || /\$[A-Z_]+/.test(expanded)) return null
  return posix.resolve(expanded)
}

export function isInside(child: string, root: string, platform: Platform = process.platform): boolean {
  const P = pathFor(platform)
  const fold = (s: string) => (caseInsensitive(platform) ? s.toLowerCase() : s)
  const c = fold(P.resolve(child))
  const r = fold(P.resolve(root)).replace(platform === 'win32' ? /\\+$/ : /\/+$/, '')
  if (r === '') return true // the filesystem root
  return c === r || c.startsWith(`${r}${P.sep}`)
}

// The real place a path ends up after links and junctions, for a file that might not be
// there yet too (the nearest folder that is gets followed). Current platform only
export function realPath(p: string): string {
  const P = pathFor(process.platform)
  let existing = p
  const rest: string[] = []
  while (!existsSync(existing)) {
    const up = P.dirname(existing)
    if (up === existing) return p
    rest.unshift(P.basename(existing))
    existing = up
  }
  return P.join(realpathSync.native(existing), ...rest)
}

// Inside one of the roots, as written and after following links (a link inside the save
// folder pointing at the system folder doesn't count as inside)
export function insideRoots(p: string, roots: string[], platform: Platform = process.platform, real: (p: string) => string = realPath): boolean {
  const ok = roots.filter(r => isInside(p, r, platform))
  if (ok.length === 0) return false
  const resolved = real(p)
  return ok.some(r => isInside(resolved, real(r), platform))
}

// Can the window open this in the file manager? Only folders (never a program or a document
// that would start one), and only the app's own
export function allowedFolder(p: unknown, roots: string[], platform: Platform = process.platform): string | null {
  const path = localPath(p, platform)
  if (!path || !insideRoots(path, roots, platform)) return null
  try { return statSync(path).isDirectory() ? path : null } catch { return null }
}

// Files the user picked in an Open or Save dialog this session, which the window may then use
export class PickedPaths {
  private files = new Set<string>()
  private folders = new Set<string>()
  constructor(private platform: Platform = process.platform) {}
  private key(p: string) { return caseInsensitive(this.platform) ? p.toLowerCase() : p }
  addFile(p: string | null | undefined) { const full = localPath(p, this.platform); if (full) this.files.add(this.key(full)) }
  addFolder(p: string | null | undefined) { const full = localPath(p, this.platform); if (full) this.folders.add(this.key(full)) }
  hasFile(p: unknown): boolean { const full = localPath(p, this.platform); return !!full && this.files.has(this.key(full)) }
  insideFolder(p: unknown): boolean {
    const full = localPath(p, this.platform)
    return !!full && [...this.folders].some(root => isInside(full, root, this.platform))
  }
}
