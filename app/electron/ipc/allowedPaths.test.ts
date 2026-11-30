import { describe, it, expect } from 'vitest'
import { mkdtempSync, mkdirSync, writeFileSync, symlinkSync } from 'fs'
import { tmpdir } from 'os'
import { join } from 'path'
import { expandEnvVars, localPath, isInside, insideRoots, allowedFolder, PickedPaths } from './allowedPaths'

describe('localPath', () => {
  const env = { USERPROFILE: 'C:\\Users\\José', HOME: '/home/jo' }

  it('takes plain Windows paths and expands %VARS%', () => {
    expect(localPath('%USERPROFILE%\\AppData\\LocalLow', 'win32', env)).toBe('C:\\Users\\José\\AppData\\LocalLow')
    expect(localPath('c:/Games/worldbox/', 'win32', env)).toBe('c:\\Games\\worldbox')
  })

  it('refuses network, device, relative and stream paths on Windows', () => {
    for (const bad of ['\\\\server\\share\\x', '\\\\?\\C:\\x', 'relative\\x', 'C:x', 'C:\\a.txt:hidden', 'C:\\a|b', '%NOPE%\\x', '', 42, null]) {
      expect(localPath(bad, 'win32', env)).toBeNull()
    }
  })

  it('takes absolute macOS/Linux paths and expands ~ and $HOME', () => {
    expect(localPath('~/.config/unity3d', 'linux', env)).toBe('/home/jo/.config/unity3d')
    expect(localPath('$HOME/Library/../Library', 'darwin', env)).toBe('/home/jo/Library')
    expect(localPath('relative/x', 'linux', env)).toBeNull()
    expect(localPath('/a\0b', 'linux', env)).toBeNull()
    expect(localPath('$UNSET_THING/x', 'linux', env)).toBeNull()
  })

  it('leaves ~ alone when there is no home', () => {
    expect(expandEnvVars('~/x', 'linux', {})).toBe('~/x')
  })
})

describe('isInside', () => {
  it('compares Windows and macOS paths without case, Linux with', () => {
    expect(isInside('C:\\Games\\WorldBox\\Mods\\x', 'c:\\games\\worldbox', 'win32')).toBe(true)
    expect(isInside('/Users/a/Library/X', '/users/a/library', 'darwin')).toBe(true)
    expect(isInside('/home/a/X', '/home/A', 'linux')).toBe(false)
  })

  it("doesn't count a folder that only starts with the same letters", () => {
    expect(isInside('C:\\Games\\worldbox2', 'C:\\Games\\worldbox', 'win32')).toBe(false)
    expect(isInside('/srv/wb2', '/srv/wb', 'linux')).toBe(false)
    expect(isInside('C:\\Games\\worldbox\\..\\other', 'C:\\Games\\worldbox', 'win32')).toBe(false)
  })
})

describe('insideRoots', () => {
  it('follows links, so a link out of a root does not count', () => {
    const base = mkdtempSync(join(tmpdir(), 'wbs-paths-'))
    const root = join(base, 'root')
    const outside = join(base, 'outside')
    mkdirSync(root); mkdirSync(outside)
    writeFileSync(join(outside, 'secret.txt'), 'x')
    let linked = false
    try { symlinkSync(outside, join(root, 'link'), 'junction'); linked = true } catch { /* no rights to make links here */ }
    expect(insideRoots(join(root, 'a.txt'), [root])).toBe(true)
    if (linked) expect(insideRoots(join(root, 'link', 'secret.txt'), [root])).toBe(false)
    expect(insideRoots(join(outside, 'secret.txt'), [root])).toBe(false)
  })

  it('uses the resolver it is given for other platforms', () => {
    const real = (p: string) => (p.startsWith('/data/wb/evil') ? '/etc/passwd' : p)
    expect(insideRoots('/data/wb/saves/save1', ['/data/wb'], 'linux', real)).toBe(true)
    expect(insideRoots('/data/wb/evil', ['/data/wb'], 'linux', real)).toBe(false)
  })
})

describe('allowedFolder', () => {
  it('only opens existing folders inside a root, never files', () => {
    const root = mkdtempSync(join(tmpdir(), 'wbs-open-'))
    mkdirSync(join(root, 'saves'))
    writeFileSync(join(root, 'run.bat'), 'x')
    expect(allowedFolder(join(root, 'saves'), [root])).toBe(join(root, 'saves'))
    expect(allowedFolder(join(root, 'run.bat'), [root])).toBeNull()
    expect(allowedFolder(join(root, 'missing'), [root])).toBeNull()
    expect(allowedFolder(tmpdir(), [root])).toBeNull()
  })
})

describe('PickedPaths', () => {
  it('remembers picked files exactly and picked folders with everything inside', () => {
    const picked = new PickedPaths('win32')
    picked.addFile('C:\\Users\\a\\map.wbox')
    picked.addFolder('D:\\Exports')
    expect(picked.hasFile('c:\\users\\A\\MAP.wbox')).toBe(true)
    expect(picked.hasFile('C:\\Users\\a\\other.wbox')).toBe(false)
    expect(picked.insideFolder('D:\\Exports\\world\\map.wbox')).toBe(true)
    expect(picked.insideFolder('D:\\Exports2\\x')).toBe(false)
  })
})
