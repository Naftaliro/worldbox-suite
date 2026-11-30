import { ipcMain, app, BrowserWindow, shell } from 'electron'
import https from 'https'
import fs from 'fs'
// plain fs, without Electron's asar patching: the unpacked portable update contains
// resources/app.asar, which the patched fs treats as a folder and fails to delete
import originalFs from 'original-fs'
import path from 'path'
import { createHash } from 'crypto'
import { spawn, execFile } from 'child_process'
import {
  updateScript, updaterWindowCommand, uninstallerFor, installerUpdateArgs, isNsisInstaller, APP_EXE_NAME,
  RELEASE_SIGNER, signatureQueryScript, signedByUs, folderSignaturesScript, updatePackageProblem, expandArchiveScript, psJson,
  type SignatureInfo,
} from './winScripts'
import { redirectTarget } from './httpsOnly'
import {
  LATEST_RELEASE_API, RELEASES_PAGE, GITHUB_OWNER, GITHUB_REPO, isReleaseDownload, checksumFromYml,
  type GithubRelease, type InstallContext, type UpdatePlan, type UpdaterState,
} from './updateCore'
import { UpdateController, type PreparedUpdate } from './updateController'
import { loadSettings } from './appSettings'

const CHECK_EVERY_MS = 6 * 60 * 60 * 1000
const FIRST_CHECK_AFTER_MS = 5000

function currentVersion(): string {
  try { return app.getVersion() } catch { return '0.0.0' }
}
const userAgent = () => `WorldBoxStudio/${currentVersion()}`

// Installed with the setup exe (so the OS knows the version) or the portable zip. Updates go
// the same way they came in
function installContext(): InstallContext {
  const exe = app.getPath('exe')
  return {
    platform: process.platform,
    arch: process.arch,
    installedWithSetup: process.platform === 'win32' && app.isPackaged && fs.existsSync(uninstallerFor(exe)),
    appImagePath: process.platform === 'linux' && app.isPackaged ? process.env.APPIMAGE || undefined : undefined,
  }
}

function send(channel: string, payload: unknown): void {
  for (const win of BrowserWindow.getAllWindows()) {
    try { if (!win.isDestroyed() && !win.webContents.isDestroyed()) win.webContents.send(channel, payload) } catch { /* closing */ }
  }
}

// ── HTTP ─────────────────────────────────────────────────────────────────────

function httpsGet(url: string, onResponse: (res: import('http').IncomingMessage) => void, onError: (err: Error) => void, accept?: string, redirects = 0, timeoutMs = 15000): void {
  if (redirects > 10) return onError(new Error('too many redirects'))
  if (!url.startsWith('https://')) return onError(new Error('updates only come over https'))
  const req = https.get(url, { headers: { 'User-Agent': userAgent(), ...(accept ? { Accept: accept } : {}) } }, (res) => {
    if ([301, 302, 303, 307, 308].includes(res.statusCode || 0) && res.headers.location) {
      res.resume()
      const next = redirectTarget(url, res.headers.location)
      if (!next) return onError(new Error('GitHub sent the download somewhere other than https'))
      return httpsGet(next, onResponse, onError, accept, redirects + 1, timeoutMs)
    }
    if (res.statusCode !== 200) {
      res.resume()
      return onError(new Error(`GitHub answered HTTP ${res.statusCode}`))
    }
    onResponse(res)
  })
  req.on('error', onError)
  req.setTimeout(timeoutMs, () => req.destroy(new Error('the connection timed out')))
}

function httpsGetText(url: string, accept?: string): Promise<string> {
  return new Promise((resolve, reject) => {
    httpsGet(url, (res) => {
      const chunks: Buffer[] = []
      let size = 0
      res.on('data', (c: Buffer) => {
        size += c.length
        // release info and checksum files are small; anything huge isn't one
        if (size > 5 * 1024 * 1024) { res.destroy(); reject(new Error('the answer was too big')); return }
        chunks.push(c)
      })
      res.on('end', () => resolve(Buffer.concat(chunks).toString('utf-8')))
      res.on('error', reject)
    }, reject, accept)
  })
}

async function fetchLatest(): Promise<GithubRelease> {
  const json = JSON.parse(await httpsGetText(LATEST_RELEASE_API, 'application/vnd.github+json'))
  if (!json || typeof json.tag_name !== 'string' || !Array.isArray(json.assets)) throw new Error('GitHub sent something that isn\'t a release')
  return json as GithubRelease
}

function downloadFile(url: string, dest: string, onProgress: (pct: number) => void): Promise<void> {
  return new Promise((resolve, reject) => {
    httpsGet(url, (res) => {
      const total = parseInt(res.headers['content-length'] || '0', 10)
      let received = 0
      let last = -1
      const file = fs.createWriteStream(dest)
      res.on('data', (chunk: Buffer) => {
        received += chunk.length
        if (!file.write(chunk)) { res.pause(); file.once('drain', () => res.resume()) }
        if (total > 0) {
          const pct = Math.round((received / total) * 100)
          if (pct !== last) { last = pct; onProgress(pct) }
        }
      })
      res.on('end', () => {
        file.end()
        // a dropped connection can still end "normally" with only part of the file
        file.on('finish', () => (total > 0 && received !== total ? reject(new Error(`the download stopped early (${received} of ${total} bytes)`)) : resolve()))
        file.on('error', reject)
      })
      res.on('error', (err) => { file.destroy(); reject(err) })
    }, reject, undefined, 0, 10 * 60 * 1000)
  })
}

function hashFile(file: string, algo: 'sha256' | 'sha512'): Buffer {
  const h = createHash(algo)
  const fd = originalFs.openSync(file, 'r')
  try {
    const buf = Buffer.alloc(1024 * 1024)
    let n: number
    while ((n = originalFs.readSync(fd, buf, 0, buf.length, null)) > 0) h.update(buf.subarray(0, n))
  } finally {
    originalFs.closeSync(fd)
  }
  return h.digest()
}

function cleanDir(dir: string): void {
  try { if (originalFs.existsSync(dir)) originalFs.rmSync(dir, { recursive: true, force: true }) } catch { /* best effort */ }
}

// ── Windows ──────────────────────────────────────────────────────────────────

function powershell(script: string, timeout: number): Promise<string | null> {
  return new Promise((resolve) => {
    execFile('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', script], { windowsHide: true, timeout, maxBuffer: 16 * 1024 * 1024 }, (err, stdout) => resolve(err ? null : String(stdout)))
  })
}

async function readSignature(file: string): Promise<SignatureInfo | null> {
  const out = await powershell(signatureQueryScript(file), 60000)
  try { return out ? psJson(out) as SignatureInfo : null } catch { return null }
}

async function readFolderSignatures(dir: string): Promise<SignatureInfo[] | null> {
  const out = await powershell(folderSignaturesScript(dir), 180000)
  try { const list = out ? psJson(out) : null; return Array.isArray(list) ? list : null } catch { return null }
}

function windowsUpdateDir(): string {
  return path.join(process.env.LOCALAPPDATA || app.getPath('temp'), 'worldbox-studio-update')
}

function readHead(file: string, bytes: number): Buffer {
  const head = Buffer.alloc(bytes)
  const fd = fs.openSync(file, 'r')
  try { return head.subarray(0, fs.readSync(fd, head, 0, bytes, 0)) } finally { fs.closeSync(fd) }
}

// The installed copy: download the setup exe, check it's an NSIS installer signed by
// RELEASE_SIGNER (the signature covers the whole installer, app files included, and only the
// release build can make one), then run it silently when the app closes or restarts
async function prepareSetup(plan: UpdatePlan, progress: (stage: string, pct: number) => void): Promise<PreparedUpdate> {
  const asset = plan.asset!
  if (!isReleaseDownload(asset.browser_download_url, 'exe')) throw new Error("That download isn't one of this app's releases.")
  const dir = windowsUpdateDir()
  cleanDir(dir)
  fs.mkdirSync(dir, { recursive: true })
  const setup = path.join(dir, asset.name)
  progress('Downloading the update...', 0)
  await downloadFile(asset.browser_download_url, setup, pct => progress('Downloading the update...', pct))
  progress('Checking the download...', 100)
  if (!isNsisInstaller(readHead(setup, 1024 * 1024))) { cleanDir(dir); throw new Error("The downloaded installer isn't valid.") }
  progress('Checking the signature...', 100)
  const sig = await readSignature(setup)
  if (!sig || !signedByUs(sig)) {
    cleanDir(dir)
    throw new Error(sig ? `The downloaded installer isn't signed by ${RELEASE_SIGNER}, so it won't be run.` : "Couldn't check the downloaded installer's signature.")
  }
  // what was checked, so a file swapped in afterwards doesn't get run
  const checked = hashFile(setup, 'sha256')
  return {
    async apply(relaunch) {
      if (!hashFile(setup, 'sha256').equals(checked)) throw new Error('the downloaded installer changed after it was checked')
      // straight to the exe, no cmd in between, so nothing in the path gets parsed. The
      // installer waits for the app to close (and closes it if it doesn't)
      spawn(setup, installerUpdateArgs(relaunch), { detached: true, stdio: 'ignore' }).unref()
    },
  }
}

function expandZip(zipPath: string, destDir: string): Promise<void> {
  return new Promise((resolve, reject) => {
    execFile('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', expandArchiveScript(zipPath, destDir)], { windowsHide: true, timeout: 300000 }, (err, _o, stderr) => {
      if (err) reject(new Error(String(stderr || err.message).trim().split(/\r?\n/)[0]))
      else resolve()
    })
  })
}

// Unpack the portable zip and check it the same way as the installer (updatePackageProblem).
// sourceDir = the folder to copy over the app, only when everything checked out
export async function unpackAndCheckUpdate(zipPath: string, extractDir: string): Promise<{ sourceDir: string } | { error: string }> {
  try {
    await expandZip(zipPath, extractDir)
  } catch (err) {
    return { error: `Couldn't unpack the update: ${(err as Error).message}.` }
  }
  // flat zip (exe at the root), or everything in one folder
  const dirs = [extractDir, ...originalFs.readdirSync(extractDir, { withFileTypes: true }).filter(d => d.isDirectory()).map(d => path.join(extractDir, d.name))]
  const dir = dirs.find(d => originalFs.existsSync(path.join(d, APP_EXE_NAME)))
  if (!dir) return { error: `The update doesn't have ${APP_EXE_NAME} in it.` }
  const sigs = await readFolderSignatures(dir)
  const problem = sigs ? updatePackageProblem(sigs, path.join(dir, APP_EXE_NAME), dir) : "Couldn't check the update's signature."
  return problem ? { error: problem } : { sourceDir: dir }
}

// The portable copy: download the zip, unpack it, check the signatures, then a small .bat
// copies it over the app's folder once the app has closed (the app's data folder is never touched)
async function prepareZip(plan: UpdatePlan, progress: (stage: string, pct: number) => void): Promise<PreparedUpdate> {
  const asset = plan.asset!
  if (!isReleaseDownload(asset.browser_download_url, 'zip')) throw new Error("That download isn't one of this app's releases.")
  const dir = windowsUpdateDir()
  cleanDir(dir)
  const extractDir = path.join(dir, 'extracted')
  fs.mkdirSync(extractDir, { recursive: true })
  const zip = path.join(dir, asset.name)
  progress('Downloading the update...', 0)
  await downloadFile(asset.browser_download_url, zip, pct => progress('Downloading the update...', pct))
  const magic = readHead(zip, 4)
  if (magic[0] !== 0x50 || magic[1] !== 0x4b) { cleanDir(dir); throw new Error("The download isn't a zip file.") }
  progress('Checking the signatures...', 100)
  const checked = await unpackAndCheckUpdate(zip, extractDir)
  if ('error' in checked) { cleanDir(dir); throw new Error(checked.error) }
  return {
    async apply(relaunch) {
      const bat = path.join(dir, 'wbs-update.bat')
      fs.writeFileSync(bat, updateScript({ sourceDir: checked.sourceDir, appExe: app.getPath('exe'), relaunch }), 'utf-8')
      const launch = updaterWindowCommand(bat)
      spawn('cmd.exe', [launch.args], { env: { ...process.env, ...launch.env }, detached: true, stdio: 'ignore', windowsVerbatimArguments: true }).unref()
    },
  }
}

// ── Linux AppImage ───────────────────────────────────────────────────────────

// Download the new AppImage next to the running one, check its sha512 against the release's
// latest-linux.yml, and swap it in. Linux keeps running the old file (it's still open), so the
// swap can happen right away; the new version starts on the next launch or the Restart button
async function prepareAppImage(plan: UpdatePlan, progress: (stage: string, pct: number) => void): Promise<PreparedUpdate> {
  const asset = plan.asset!
  const yml = plan.checksumAsset!
  const target = installContext().appImagePath
  if (!target) throw new Error("This copy isn't running from an AppImage.")
  if (!isReleaseDownload(asset.browser_download_url, 'AppImage') || !isReleaseDownload(yml.browser_download_url, 'yml')) throw new Error("That download isn't one of this app's releases.")
  const expected = checksumFromYml(await httpsGetText(yml.browser_download_url), asset.name)
  if (!expected) throw new Error("The release doesn't list a checksum for the AppImage.")
  const tmp = path.join(path.dirname(target), `.${path.basename(target)}.update`)
  try { fs.rmSync(tmp, { force: true }) } catch { /* not there */ }
  progress('Downloading the update...', 0)
  try {
    await downloadFile(asset.browser_download_url, tmp, pct => progress('Downloading the update...', pct))
  } catch (err) {
    try { fs.rmSync(tmp, { force: true }) } catch { /* ignore */ }
    throw new Error(`${(err as Error).message}. Is the AppImage's folder writable?`)
  }
  progress('Checking the download...', 100)
  const size = fs.statSync(tmp).size
  if ((expected.size !== undefined && size !== expected.size) || hashFile(tmp, 'sha512').toString('base64') !== expected.sha512) {
    fs.rmSync(tmp, { force: true })
    throw new Error("The downloaded AppImage doesn't match the release's checksum.")
  }
  fs.chmodSync(tmp, 0o755)
  fs.renameSync(tmp, target)
  return {
    async apply(relaunch) {
      if (relaunch) app.relaunch({ execPath: target, args: process.argv.slice(1) })
    },
  }
}

function prepare(plan: UpdatePlan, progress: (stage: string, pct: number) => void): Promise<PreparedUpdate> {
  if (plan.method === 'win-setup') return prepareSetup(plan, progress)
  if (plan.method === 'win-zip') return prepareZip(plan, progress)
  if (plan.method === 'appimage') return prepareAppImage(plan, progress)
  return Promise.reject(new Error('This copy updates from the release page.'))
}

// ── Wiring ───────────────────────────────────────────────────────────────────

export const updater = new UpdateController({
  currentVersion,
  context: installContext,
  fetchLatest,
  autoUpdate: () => loadSettings().autoUpdate !== false,
  prepare,
  emit: (state: UpdaterState) => send('updater:state', state),
})

let quitting = false

export function setupUpdaterHandlers() {
  ipcMain.handle('updater:getVersion', () => ({ version: currentVersion() }))
  ipcMain.handle('updater:state', () => updater.state)
  ipcMain.handle('updater:check', () => updater.check(true))
  ipcMain.handle('updater:download', () => updater.download())
  ipcMain.handle('updater:restart', async () => {
    const res = await updater.applyNow()
    if (res.success) {
      quitting = true
      // the installer / script needs the app gone; the AppImage relaunches itself
      setTimeout(() => app.quit(), 800)
    }
    return res
  })
  // only this repo's pages: openExternal hands anything else (file:, other app protocols) to the OS
  ipcMain.handle('updater:openReleasePage', (_event, url?: string) => {
    const target = typeof url === 'string' && url.startsWith(`https://github.com/${GITHUB_OWNER}/${GITHUB_REPO}/`) ? url : RELEASES_PAGE
    void shell.openExternal(target)
    return { success: true }
  })

  // a ready update goes in as the app closes (no relaunch)
  app.on('before-quit', (e) => {
    if (quitting || !updater.ready) return
    e.preventDefault()
    quitting = true
    void updater.applyOnQuit().finally(() => app.quit())
  })

  // only packaged copies have releases to compare against
  if (app.isPackaged) {
    setTimeout(() => void updater.check(false), FIRST_CHECK_AFTER_MS)
    setInterval(() => void updater.check(false), CHECK_EVERY_MS).unref?.()
  }
}
