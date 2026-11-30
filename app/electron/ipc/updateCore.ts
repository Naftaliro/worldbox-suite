// What the updater decides, without Electron or the network: is there a newer release, and
// which of its files this copy of the app should update with. updater.ts does the downloading.

export const GITHUB_OWNER = 'Naftaliro'
export const GITHUB_REPO = 'worldbox-suite'
export const LATEST_RELEASE_API = `https://api.github.com/repos/${GITHUB_OWNER}/${GITHUB_REPO}/releases/latest`
export const RELEASES_PAGE = `https://github.com/${GITHUB_OWNER}/${GITHUB_REPO}/releases/latest`

// App releases are tagged v1.2.3. The repo has only ever had app releases on it; anything
// that doesn't look like a version (a tag for something else) is never treated as an update
export const VERSION_TAG = /^v?(\d+)\.(\d+)\.(\d+)$/

export interface GithubAsset {
  name: string
  browser_download_url: string
  size: number
}

export interface GithubRelease {
  tag_name: string
  name?: string
  body?: string | null
  html_url: string
  published_at?: string
  draft?: boolean
  prerelease?: boolean
  assets: GithubAsset[]
}

// win-setup: the installed copy, updates silently with the new signed setup exe
// appimage: Linux AppImage, swaps in the new AppImage (checked against the release's sha512)
// manual: everything else (the portable Windows zip, macOS until the app is notarized, the
// .deb): show it, link the page. The portable zip isn't updated in place: only its exe carries
// a signature, and the app's code (resourcespp.asar) and the bundled mod packs next to it
// can't, so a swapped zip with a genuine exe would pass every check the app can make
export type UpdateMethod = 'win-setup' | 'appimage' | 'manual'

export interface InstallContext {
  platform: NodeJS.Platform
  arch: string
  // Windows: the uninstaller is next to the exe (installed with the setup, not the zip)
  installedWithSetup: boolean
  // Linux: the AppImage file the app runs from ($APPIMAGE), when it is one
  appImagePath?: string
}

export interface UpdatePlan {
  available: boolean
  currentVersion: string
  latestVersion: string
  releaseNotes: string
  releaseUrl: string
  publishedAt: string
  method: UpdateMethod
  // the file to download (absent for manual)
  asset?: GithubAsset
  // electron-builder's latest*.yml for the asset, with its sha512 (AppImage, Windows setup)
  checksumAsset?: GithubAsset
}

export function parseVersion(v: string): [number, number, number] | null {
  const m = VERSION_TAG.exec(v.trim())
  return m ? [Number(m[1]), Number(m[2]), Number(m[3])] : null
}

// >0 when a is newer than b. Anything that isn't x.y.z counts as older than everything
export function compareVersions(a: string, b: string): number {
  const pa = parseVersion(a)
  const pb = parseVersion(b)
  if (!pa || !pb) return pa ? 1 : pb ? -1 : 0
  for (let i = 0; i < 3; i++) {
    const diff = pa[i] - pb[i]
    if (diff !== 0) return diff
  }
  return 0
}

const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

// Only ever a file from this repo's own releases, with a plain file name
export function isReleaseDownload(url: unknown, ext: string): boolean {
  if (typeof url !== 'string') return false
  const re = new RegExp(`^https://github\\.com/${GITHUB_OWNER}/${GITHUB_REPO}/releases/download/[^/?#]+/[\\w.\\- ]+\\.${esc(ext)}$`, 'i')
  return re.test(url)
}

export function isPlainAssetName(name: unknown, ext: string): name is string {
  return typeof name === 'string' && new RegExp(`^[\\w.\\- ]+\\.${esc(ext)}$`, 'i').test(name) && !name.includes('..')
}

// The asset names the build makes (package.json build.*.artifactName)
const linuxArch = (arch: string) => (arch === 'x64' ? '(x64|x86_64|amd64)' : esc(arch))
export const assetPatterns = {
  winSetup: /^WorldBox-Studio-Setup-\d+\.\d+\.\d+\.exe$/i,
  winZip: /^WorldBox-Studio-\d+\.\d+\.\d+-win\.zip$/i,
  appImage: (arch: string) => new RegExp(`^WorldBox-Studio-\\d+\\.\\d+\\.\\d+-linux-${linuxArch(arch)}\\.AppImage$`, 'i'),
  linuxYml: /^latest-linux(-arm64)?\.yml$/i,
  winYml: /^latest\.yml$/i,
}

export function planUpdate(release: GithubRelease, currentVersion: string, ctx: InstallContext): UpdatePlan {
  const latestVersion = release.tag_name.replace(/^v/, '')
  const usable = !release.draft && !release.prerelease && !!parseVersion(release.tag_name)
  const base = {
    available: usable && compareVersions(latestVersion, currentVersion) > 0,
    currentVersion,
    latestVersion,
    releaseNotes: release.body || '',
    releaseUrl: release.html_url || RELEASES_PAGE,
    publishedAt: release.published_at || '',
  }
  const find = (re: RegExp, ext: string) => release.assets.find(a => re.test(a.name) && isPlainAssetName(a.name, ext) && isReleaseDownload(a.browser_download_url, ext))

  if (ctx.platform === 'win32') {
    const setup = find(assetPatterns.winSetup, 'exe')
    // electron-builder's latest.yml has the installer's sha512: what an unsigned build trusts
    // its updates by (see installerProblem in winScripts.ts)
    const yml = release.assets.find(a => assetPatterns.winYml.test(a.name) && isReleaseDownload(a.browser_download_url, 'yml'))
    if (ctx.installedWithSetup && setup) return { ...base, method: 'win-setup', asset: setup, ...(yml ? { checksumAsset: yml } : {}) }
  }
  if (ctx.platform === 'linux' && ctx.appImagePath) {
    const image = find(assetPatterns.appImage(ctx.arch), 'AppImage')
    const ymlName = ctx.arch === 'arm64' ? 'latest-linux-arm64.yml' : 'latest-linux.yml'
    const yml = release.assets.find(a => a.name.toLowerCase() === ymlName && isReleaseDownload(a.browser_download_url, 'yml'))
    if (image && yml) return { ...base, method: 'appimage', asset: image, checksumAsset: yml }
  }
  return { ...base, method: 'manual' }
}

/**
 * The sha512 (base64, as electron-builder writes it) and size a latest*.yml gives for one
 * file. The file looks like:
 *   files:
 *     - url: WorldBox-Studio-1.0.0-linux-x86_64.AppImage
 *       sha512: abc...==
 *       size: 123
 * Only that small shape is read, not YAML in general
 */
export function checksumFromYml(yml: string, fileName: string): { sha512: string; size?: number } | null {
  const lines = yml.split(/\r?\n/)
  for (let i = 0; i < lines.length; i++) {
    const m = /^\s*-\s*url:\s*['"]?([^'"]+?)['"]?\s*$/.exec(lines[i])
    if (!m || m[1] !== fileName) continue
    let sha512: string | undefined
    let size: number | undefined
    for (let j = i + 1; j < lines.length && !/^\s*-\s/.test(lines[j]) && /^\s+\S/.test(lines[j]); j++) {
      const s = /^\s*sha512:\s*['"]?([A-Za-z0-9+/=]+)['"]?\s*$/.exec(lines[j])
      if (s) sha512 = s[1]
      const z = /^\s*size:\s*(\d+)\s*$/.exec(lines[j])
      if (z) size = Number(z[1])
    }
    return sha512 ? { sha512, size } : null
  }
  return null
}

/** The `version:` line at the top of a latest*.yml (which build the checksums belong to) */
export function versionFromYml(yml: string): string | null {
  const m = /^version:\s*['"]?(\d+\.\d+\.\d+)['"]?\s*$/m.exec(yml)
  return m ? m[1] : null
}

// What the window is shown about updates (one state, pushed from the main process)
export type UpdatePhase = 'idle' | 'checking' | 'uptodate' | 'available' | 'downloading' | 'ready' | 'error'

export interface UpdaterState {
  phase: UpdatePhase
  plan?: UpdatePlan
  // download progress 0-100 and what's happening
  pct?: number
  stage?: string
  message?: string
  // the last check was asked for by the user (so "up to date" and errors get shown)
  manual?: boolean
}
