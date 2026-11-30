import { describe, it, expect } from 'vitest'
import { compareVersions, planUpdate, isReleaseDownload, isPlainAssetName, checksumFromYml, versionFromYml, type GithubRelease, type InstallContext } from './updateCore'

const dl = (name: string, tag = 'v1.2.0') => `https://github.com/Naftaliro/worldbox-suite/releases/download/${tag}/${name}`
const asset = (name: string, url = dl(name)) => ({ name, browser_download_url: url, size: 100 })

const release = (over: Partial<GithubRelease> = {}): GithubRelease => ({
  tag_name: 'v1.2.0',
  body: 'notes',
  html_url: 'https://github.com/Naftaliro/worldbox-suite/releases/tag/v1.2.0',
  published_at: '2026-12-01T00:00:00Z',
  assets: [
    asset('WorldBox-Studio-Setup-1.2.0.exe'),
    asset('WorldBox-Studio-1.2.0-win.zip'),
    asset('WorldBox-Studio-1.2.0-linux-x86_64.AppImage'),
    asset('WorldBox-Studio-1.2.0-linux-amd64.deb'),
    asset('WorldBox-Studio-1.2.0-mac-arm64.dmg'),
    asset('latest.yml'),
    asset('latest-linux.yml'),
  ],
  ...over,
})

const win: InstallContext = { platform: 'win32', arch: 'x64', installedWithSetup: true }

describe('compareVersions', () => {
  it('compares numerically, with or without v', () => {
    expect(compareVersions('1.10.0', '1.9.9')).toBeGreaterThan(0)
    expect(compareVersions('v1.2.0', '1.2.0')).toBe(0)
    expect(compareVersions('1.2.0', '1.2.1')).toBeLessThan(0)
  })
  it('treats anything that is not x.y.z as older', () => {
    expect(compareVersions('mods-2026', '0.1.0')).toBeLessThan(0)
    expect(compareVersions('1.0.0', 'garbage')).toBeGreaterThan(0)
  })
})

describe('planUpdate', () => {
  it('installed Windows copy updates with the setup exe', () => {
    const plan = planUpdate(release(), '1.1.0', win)
    expect(plan).toMatchObject({ available: true, latestVersion: '1.2.0', method: 'win-setup', releaseNotes: 'notes' })
    expect(plan.asset?.name).toBe('WorldBox-Studio-Setup-1.2.0.exe')
    // latest.yml comes along: unsigned builds trust the installer by its sha512
    expect(plan.checksumAsset?.name).toBe('latest.yml')
  })

  it('installed Windows copy still plans the setup without latest.yml (signed builds can use it)', () => {
    const plan = planUpdate(release({ assets: [asset('WorldBox-Studio-Setup-1.2.0.exe')] }), '1.1.0', win)
    expect(plan.method).toBe('win-setup')
    expect(plan.checksumAsset).toBeUndefined()
  })

  it("never takes a latest.yml from somewhere else", () => {
    const plan = planUpdate(release({ assets: [asset('WorldBox-Studio-Setup-1.2.0.exe'), asset('latest.yml', 'https://evil.example/latest.yml')] }), '1.1.0', win)
    expect(plan.checksumAsset).toBeUndefined()
  })

  it('portable Windows copy gets the release page (its app.asar and mod packs carry no signature)', () => {
    const plan = planUpdate(release(), '1.1.0', { ...win, installedWithSetup: false })
    expect(plan).toMatchObject({ available: true, method: 'manual' })
    expect(plan.asset).toBeUndefined()
  })

  it('AppImage swaps itself, with the checksum file', () => {
    const plan = planUpdate(release(), '1.1.0', { platform: 'linux', arch: 'x64', installedWithSetup: false, appImagePath: '/home/a/WorldBox.AppImage' })
    expect(plan.method).toBe('appimage')
    expect(plan.asset?.name).toBe('WorldBox-Studio-1.2.0-linux-x86_64.AppImage')
    expect(plan.checksumAsset?.name).toBe('latest-linux.yml')
  })

  it('macOS, the .deb and anything without a matching file get the release page', () => {
    expect(planUpdate(release(), '1.1.0', { platform: 'darwin', arch: 'arm64', installedWithSetup: false }).method).toBe('manual')
    expect(planUpdate(release(), '1.1.0', { platform: 'linux', arch: 'x64', installedWithSetup: false }).method).toBe('manual')
    expect(planUpdate(release({ assets: [] }), '1.1.0', win)).toMatchObject({ available: true, method: 'manual' })
    // AppImage without its checksum file isn't swapped in
    expect(planUpdate(release({ assets: [asset('WorldBox-Studio-1.2.0-linux-x86_64.AppImage')] }), '1.1.0', { platform: 'linux', arch: 'x64', installedWithSetup: false, appImagePath: '/a' }).method).toBe('manual')
  })

  it('nothing to do when the release is the same or older, a draft, a prerelease or not a version', () => {
    expect(planUpdate(release(), '1.2.0', win).available).toBe(false)
    expect(planUpdate(release(), '2.0.0', win).available).toBe(false)
    expect(planUpdate(release({ draft: true }), '1.0.0', win).available).toBe(false)
    expect(planUpdate(release({ prerelease: true }), '1.0.0', win).available).toBe(false)
    expect(planUpdate(release({ tag_name: 'mod-pack-3' }), '1.0.0', win).available).toBe(false)
  })

  it("ignores files that aren't this repo's release downloads", () => {
    const evil = release({ assets: [asset('WorldBox-Studio-Setup-1.2.0.exe', 'https://evil.example/WorldBox-Studio-Setup-1.2.0.exe')] })
    expect(planUpdate(evil, '1.1.0', win).method).toBe('manual')
    const otherRepo = release({ assets: [asset('WorldBox-Studio-Setup-1.2.0.exe', 'https://github.com/Someone/worldbox-suite/releases/download/v1.2.0/WorldBox-Studio-Setup-1.2.0.exe')] })
    expect(planUpdate(otherRepo, '1.1.0', win).method).toBe('manual')
  })
})

describe('isReleaseDownload / isPlainAssetName', () => {
  it('only takes plain file names from this repo over https', () => {
    expect(isReleaseDownload(dl('WorldBox-Studio-Setup-1.2.0.exe'), 'exe')).toBe(true)
    expect(isReleaseDownload(dl('a.exe').replace('https', 'http'), 'exe')).toBe(false)
    expect(isReleaseDownload(dl('a.exe') + '?x=1', 'exe')).toBe(false)
    expect(isReleaseDownload(dl('a.zip'), 'exe')).toBe(false)
    expect(isReleaseDownload(`https://github.com/Naftaliro/worldbox-suite/releases/download/v1/../../x.exe`, 'exe')).toBe(false)
    expect(isPlainAssetName('..\\..\\evil.exe', 'exe')).toBe(false)
    expect(isPlainAssetName('WorldBox-Studio-Setup-1.2.0.exe', 'exe')).toBe(true)
  })
})

describe('checksumFromYml', () => {
  const yml = [
    'version: 1.2.0',
    'files:',
    '  - url: WorldBox-Studio-1.2.0-linux-arm64.AppImage',
    '    sha512: AAAA',
    '    size: 5',
    '  - url: WorldBox-Studio-1.2.0-linux-x86_64.AppImage',
    '    sha512: q1w2e3+/r4==',
    '    size: 123456',
    '    blockMapSize: 99',
    'path: WorldBox-Studio-1.2.0-linux-x86_64.AppImage',
    'sha512: q1w2e3+/r4==',
    "releaseDate: '2026-12-01T00:00:00.000Z'",
  ].join('\n')

  it("reads the file's sha512 and size", () => {
    expect(checksumFromYml(yml, 'WorldBox-Studio-1.2.0-linux-x86_64.AppImage')).toEqual({ sha512: 'q1w2e3+/r4==', size: 123456 })
    expect(checksumFromYml(yml, 'WorldBox-Studio-1.2.0-linux-arm64.AppImage')).toEqual({ sha512: 'AAAA', size: 5 })
  })

  it('null for a file it does not list', () => {
    expect(checksumFromYml(yml, 'other.AppImage')).toBeNull()
    expect(checksumFromYml('', 'x')).toBeNull()
  })
})

describe('versionFromYml', () => {
  it('reads the version the checksums belong to', () => {
    expect(versionFromYml(['version: 1.2.0', 'files:', '  - url: a.exe'].join('\n'))).toBe('1.2.0')
    expect(versionFromYml("version: '1.2.0'")).toBe('1.2.0')
  })
  it('null without a plain x.y.z version line', () => {
    expect(versionFromYml('files: []')).toBeNull()
    expect(versionFromYml('version: 1.2.0-beta')).toBeNull()
    expect(versionFromYml('  version: 1.2.0')).toBeNull()
  })
})
