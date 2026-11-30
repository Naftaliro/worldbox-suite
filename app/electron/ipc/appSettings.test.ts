import { describe, it, expect, vi } from 'vitest'
vi.mock('electron', () => ({ ipcMain: { handle: () => undefined }, app: { getPath: () => '' } }))
const { cleanPatch } = await import('./appSettings')
const { worldboxDataDir } = await import('./appFolders')

describe('cleanPatch', () => {
  it('keeps known fields with the right types and drops the rest', () => {
    expect(cleanPatch({ autoUpdate: false, launchVia: 'exe', gameDir: 'D:\wb', evil: 1, legacyHandled: 'cleaned' }))
      .toEqual({ autoUpdate: false, launchVia: 'exe', gameDir: 'D:\wb', legacyHandled: 'cleaned' })
    expect(cleanPatch({ autoUpdate: 'yes', launchVia: 'cmd /c calc', importedProfiles: { a: ['x'] } })).toEqual({})
    expect(cleanPatch(null)).toEqual({})
  })
  it('clears the game folder with an empty value', () => {
    expect(cleanPatch({ gameDir: '' })).toEqual({ gameDir: undefined })
  })
})

describe('worldboxDataDir', () => {
  it("is Unity's persistent data path on each platform", () => {
    expect(worldboxDataDir('win32', { USERPROFILE: 'C:\\Users\\a' }, 'C:\\Users\\a')).toBe('C:\\Users\\a\\AppData\\LocalLow\\mkarpenko\\WorldBox')
    expect(worldboxDataDir('darwin', {}, '/Users/a')).toBe('/Users/a/Library/Application Support/mkarpenko/WorldBox')
    expect(worldboxDataDir('linux', {}, '/home/a')).toBe('/home/a/.config/unity3d/mkarpenko/WorldBox')
    expect(worldboxDataDir('linux', { XDG_CONFIG_HOME: '/cfg' }, '/home/a')).toBe('/cfg/unity3d/mkarpenko/WorldBox')
  })
})
