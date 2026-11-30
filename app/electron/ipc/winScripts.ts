// The Windows-only pieces of the updater: the .bat that puts a portable update in place, the
// PowerShell that reads signatures, and the checks on what it says. No Electron in here,
// so the tests can build them exactly like the app does and run the real thing.

import { win32 } from 'path'

// cmd reads a .bat in the console's old code page, not UTF-8, so a path like
// C:\Users\José came out garbled. 65001 is UTF-8, and it has to come before any path.
const UTF8 = 'chcp 65001 > nul'

// Text going into a .bat line, which cmd reads once: %% is the only way to get a
// literal %. None of these scripts turn on delayed expansion, so ! needs nothing.
export function batText(s: string): string {
  return s.replace(/%/g, '%%')
}

// The app's exe on Windows (electron-builder names it after productName)
export const APP_EXE_NAME = 'WorldBox Studio.exe'

export interface UpdateScriptOptions {
  // the unpacked update, already checked (the app's exe and its signature are in it)
  sourceDir: string
  // the running app's exe, which gets replaced
  appExe: string
  // start the app again once the files are in
  relaunch: boolean
}

// What runs after the portable copy quits to put a downloaded update in place. The app
// unpacks the update and checks its signature before this is written, so this only copies it over
export function updateScript(o: UpdateScriptOptions): string {
  const exeName = win32.basename(o.appExe)
  const exe = batText(exeName)
  const appDir = batText(win32.dirname(o.appExe))
  return [
    '@echo off',
    UTF8,
    'title WorldBox Studio - Updating...',
    'echo Updating WorldBox Studio, this takes a few seconds...',
    // files stay locked until every app process is gone, so wait for that (up to ~30s)
    'set /a TRIES=0',
    ':waitloop',
    `tasklist /FI "IMAGENAME eq ${exe}" /NH | find /I "${exe}" > nul`,
    'if errorlevel 1 goto closed',
    'set /a TRIES+=1',
    'if %TRIES% geq 30 goto closed',
    'timeout /t 1 /nobreak > nul',
    'goto waitloop',
    ':closed',
    '',
    `set "SRC=${batText(o.sourceDir)}"`,
    `if not exist "%SRC%\\${exe}" goto failed`,
    '',
    `robocopy "%SRC%" "${appDir}" /E /IS /IT /IM /NP /NJH /NJS > nul 2> nul`,
    // robocopy: 0-7 is success, 8 and up is an error
    'if not errorlevel 8 goto copied',
    `xcopy /E /Y /I "%SRC%\\*" "${appDir}\\" > nul`,
    'if errorlevel 1 goto failed',
    ':copied',
    ...(o.relaunch ? [`start "" "${appDir}\\${exe}"`] : []),
    ':: clean up this batch file',
    'del "%~f0"',
    'exit /b 0',
    '',
    ':failed',
    'echo.',
    "echo ERROR: The update didn't finish. Get the new version from",
    'echo https://github.com/Naftaliro/worldbox-suite/releases/latest',
    'pause',
    'exit /b 1',
  ].join('\r\n')
}

// For spawn('cmd.exe', [args], { windowsVerbatimArguments: true, env: { ...process.env, ...env } }).
// cmd drops the quotes around a path with & ( ) ^ or @ in it and then splits it there
// (C:\Program Files (x86)\... is the usual one). A path that only shows up as a %variable%
// inside quotes gets expanded by the outer cmd after that check, so it comes through whole.
// Through `start` so the script gets a console of its own (minimized) and outlives the app.
export interface CmdLaunch {
  args: string
  env: Record<string, string>
}

export function updaterWindowCommand(scriptPath: string): CmdLaunch {
  return {
    args: '/d /c start "WorldBox Studio Updater" /min cmd.exe /d /c call "%WBS_UPDATER%"',
    env: { WBS_UPDATER: scriptPath },
  }
}

// ── Installer updates ────────────────────────────────────────────────────────

// The installed (NSIS) copy has electron-builder's uninstaller next to the exe, named after
// the exe. The portable zip doesn't have one
export function uninstallerFor(appExe: string): string {
  const name = win32.basename(appExe).replace(/\.exe$/i, '')
  return win32.join(win32.dirname(appExe), `Uninstall ${name}.exe`)
}

// electron-builder's NSIS switches: silent, and an update (waits for the app to close and
// skips its pages). --force-run starts the app again when it's done, for "Restart to update";
// an update put in while the app closes leaves it closed
export function installerUpdateArgs(relaunch: boolean): string[] {
  return relaunch ? ['/S', '--updated', '--force-run'] : ['/S', '--updated']
}

// The first bytes of a download: a Windows program (MZ and PE headers) that is an NSIS
// installer. Its "NullsoftInst" header comes right after the small setup program, about
// 100 KB in, so the first 1 MB is plenty
export function isNsisInstaller(head: Uint8Array): boolean {
  const buf = Buffer.from(head.buffer, head.byteOffset, head.byteLength)
  if (buf.length < 0x40 || buf[0] !== 0x4d || buf[1] !== 0x5a) return false
  const pe = buf.readUInt32LE(0x3c)
  if (pe + 4 > buf.length || buf.toString('latin1', pe, pe + 4) !== 'PE\0\0') return false
  return buf.indexOf('NullsoftInst', 0, 'latin1') !== -1
}

// The name on the certificate releases are signed with (Microsoft Artifact Signing, the same
// identity as the developer's other apps). Artifact Signing makes a new certificate every few
// days, so there's no thumbprint to pin. What stays the same, and what signedByUs checks: the
// name (CN and O), that Microsoft's ID-verified code signing CA issued it, and the Artifact
// Signing marker in it. Not the city and state, those change if the publisher moves
export const RELEASE_SIGNER = 'Mitchell Berg'
// "Microsoft ID Verified CS AOC CA 01", "... EOC CA 03" and so on. Microsoft adds new ones now
// and then, so only the start of the name
export const RELEASE_ISSUER_PREFIX = 'Microsoft ID Verified CS '
// every Artifact Signing public trust certificate has this, plus the normal code signing one
export const ARTIFACT_SIGNING_EKU = '1.3.6.1.4.1.311.97.1.0'
export const CODE_SIGNING_EKU = '1.3.6.1.5.5.7.3.3'

// What the scripts below say about each signature
const SIGNATURE_INFO = [
  "function WbsSig($s, $p) {",
  "$c = $s.SignerCertificate; $n = ''; $subject = @(); $issuer = ''; $eku = @();",
  "if ($c) {",
  "$n = $c.GetNameInfo('SimpleName', $false); $issuer = $c.GetNameInfo('SimpleName', $true);",
  "$subject = @($c.SubjectName.Format($true) -split '\\r?\\n' | Where-Object { $_ });",
  "$eku = @($c.Extensions | Where-Object { $_ -is [System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension] } | ForEach-Object { $_.EnhancedKeyUsages } | ForEach-Object { $_.Value })",
  "};",
  "[pscustomobject]@{ path = [string]$p; status = [string]$s.Status; signer = [string]$n; subject = $subject; issuer = [string]$issuer; timestamped = ($null -ne $s.TimeStamperCertificate); eku = $eku } }",
].join(' ')

export const psQuote = (s: string) => `'${s.replace(/'/g, "''")}'`

// Windows PowerShell 5.1 writes to a pipe in the console's code page, and the console the app
// starts it in (hidden, its own) is in the PC's old OEM one (437, 850, 866...): a path with
// ü, é, Cyrillic or Chinese in it comes back as ? or garbage. Every script whose output the
// app reads starts with this: UTF-8 out, without the BOM that would trip up JSON.parse
export const PS_UTF8_OUTPUT = 'try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { };'

// What one of those scripts printed as JSON (a BOM in front, just in case, is dropped)
export function psJson(stdout: string | Buffer): unknown {
  return JSON.parse(String(stdout).replace(/^\uFEFF/, ''))
}

// Windows' own check of a file's signature, no admin needed. Status is Valid, NotSigned,
// HashMismatch, NotTrusted and so on, the same in every Windows language. Signatures stay
// Valid after the 3-day certificate runs out because the build timestamps them.
// The module comes from Windows PowerShell's own folder: started from PowerShell 7 it inherits
// a module path where 7's copy comes first and won't load. Any error stops the script, so a
// check that couldn't run never looks like an unsigned file
export function signatureQueryScript(file: string): string {
  return `$ErrorActionPreference = 'Stop'; Import-Module (Join-Path $PSHOME 'Modules\\Microsoft.PowerShell.Security'); ${PS_UTF8_OUTPUT} ${SIGNATURE_INFO}; ConvertTo-Json -Compress -Depth 4 -InputObject (WbsSig (Get-AuthenticodeSignature -LiteralPath ${psQuote(file)}) ${psQuote(file)})`
}

// The same for every program and library in a folder (an unpacked update), as a list. Each
// one also says where it is inside the folder (rel), which is what the update check goes by
export function folderSignaturesScript(dir: string): string {
  return `$ErrorActionPreference = 'Stop'; Import-Module (Join-Path $PSHOME 'Modules\\Microsoft.PowerShell.Security'); ${PS_UTF8_OUTPUT} ${SIGNATURE_INFO}; $root = (Get-Item -LiteralPath ${psQuote(dir)}).FullName.TrimEnd('\\'); $r = @(Get-ChildItem -LiteralPath ${psQuote(dir)} -Recurse -File | Where-Object { $_.Extension -in '.exe', '.dll' } | ForEach-Object { $o = WbsSig (Get-AuthenticodeSignature -LiteralPath $_.FullName) $_.FullName; $o | Add-Member -NotePropertyName rel -NotePropertyValue $_.FullName.Substring($root.Length).TrimStart('\\'); $o }); ConvertTo-Json -Compress -Depth 4 -InputObject $r`
}

export interface SignatureInfo {
  path?: string
  // where it is inside the folder that was checked (folderSignaturesScript)
  rel?: string
  status: string
  // the certificate's name (CN), '' when the file isn't signed
  signer: string
  // every part of the certificate's subject: "CN=Mitchell Berg", "O=Mitchell Berg", "L=..."
  subject?: string[]
  // the name of the CA that issued the certificate
  issuer?: string
  timestamped?: boolean
  // the certificate's extended key usage OIDs
  eku?: string[]
}

// "O=Mitchell Berg" -> Mitchell Berg. Values with a comma in them come quoted
function subjectField(sig: SignatureInfo, key: string): string | undefined {
  const hit = (sig.subject || []).find(p => p.toUpperCase().startsWith(`${key}=`))
  return hit?.slice(key.length + 1).trim().replace(/^"(.*)"$/, '$1')
}

export function signedByUs(sig: SignatureInfo): boolean {
  return sig.status === 'Valid'
    // the certificate only lasts 3 days, without a timestamp the signature wouldn't either
    && sig.timestamped === true
    && sig.signer === RELEASE_SIGNER
    && subjectField(sig, 'CN') === RELEASE_SIGNER
    && subjectField(sig, 'O') === RELEASE_SIGNER
    && typeof sig.issuer === 'string' && sig.issuer.startsWith(RELEASE_ISSUER_PREFIX)
    && Array.isArray(sig.eku) && sig.eku.includes(ARTIFACT_SIGNING_EKU) && sig.eku.includes(CODE_SIGNING_EKU)
}

// ── Unsigned builds ──────────────────────────────────────────────────────────
//
// Releases are built unsigned until code signing is set up again. An unsigned app can't ask its
// updates for a signature it doesn't have itself, so it trusts them by the release's own
// checksum instead: latest.yml (electron-builder's, from the same GitHub release, over https)
// lists the installer's sha512 and size. A signed app never goes back to that: once a copy is
// signed by RELEASE_SIGNER, every update has to be too.

// 'signature': updates must be signed by us. 'checksum': latest.yml's sha512 is enough
export type InstallerTrust = 'signature' | 'checksum'

/**
 * How this copy of the app trusts its updates, from its own exe's signature. Only a copy that
 * Windows says is plainly NotSigned gets 'checksum'; signed by us, signed by anyone else, a
 * broken signature or a check that couldn't run (null) all keep 'signature'
 */
export function installerTrust(self: SignatureInfo | null): InstallerTrust {
  if (self && self.status === 'NotSigned' && !self.signer) return 'checksum'
  return 'signature'
}

// What comparing the download with latest.yml found
export type ChecksumResult = 'match' | 'mismatch' | 'missing'

/**
 * What's wrong with a downloaded installer, null when it can run. A checksum that doesn't
 * match always stops it. One signed by us is always fine. Otherwise a 'signature' copy refuses
 * it, and a 'checksum' copy needs the checksum to match and no broken signature on it (a
 * signature that's there but not Valid means the file was changed after it was signed)
 */
export function installerProblem(trust: InstallerTrust, sig: SignatureInfo | null, checksum: ChecksumResult): string | null {
  if (checksum === 'mismatch') return "The downloaded installer doesn't match the release's checksum, so it won't be run."
  if (sig && signedByUs(sig)) return null
  if (trust === 'signature') {
    return sig ? `The downloaded installer isn't signed by ${RELEASE_SIGNER}, so it won't be run.` : "Couldn't check the downloaded installer's signature."
  }
  if (checksum !== 'match') return "The release doesn't list a checksum for its installer, so it can't be checked."
  if (sig && sig.status !== 'NotSigned' && sig.status !== 'Valid') return `The downloaded installer has a broken signature (${sig.status}), so it won't be run.`
  return null
}

/**
 * What's wrong with an unpacked portable update, null when it can go in. The app's exe has to
 * be signed by us, the same check as the installer. Every other program and library in it is
 * either unsigned (Electron's own libraries are) or validly signed: a broken signature means
 * the file was changed after it was signed.
 * root: the folder the signatures were read in. The exe is found by where it is inside it,
 * so the rest of the path (the user's name in it, any letters at all) can't get in the way
 */
export function updatePackageProblem(sigs: SignatureInfo[], appExe: string, root?: string): string | null {
  const norm = (p: string) => win32.normalize(p).toLowerCase()
  const want = root ? norm(win32.relative(root, appExe)) : norm(appExe)
  const where = (s: SignatureInfo) => (root ? (s.rel ?? (s.path ? win32.relative(root, s.path) : undefined)) : s.path)
  const same = (a?: string) => !!a && norm(a) === want
  const exe = sigs.find(s => same(where(s)))
  if (!exe) return `The update doesn't have ${win32.basename(appExe)} in it.`
  if (!signedByUs(exe)) return `${win32.basename(appExe)} in the update isn't signed by ${RELEASE_SIGNER}.`
  const broken = sigs.find(s => s.status !== 'Valid' && s.status !== 'NotSigned')
  if (broken) return `${win32.basename(broken.path || '?')} in the update has a broken signature (${broken.status}).`
  return null
}

// Unpacks a zip with Windows' own Expand-Archive (module from Windows PowerShell's folder, see
// signatureQueryScript), for powershell -Command straight from the app, no cmd in between
export function expandArchiveScript(zipPath: string, destDir: string): string {
  return `$ErrorActionPreference = 'Stop'; Import-Module (Join-Path $PSHOME 'Modules\\Microsoft.PowerShell.Archive'); ${PS_UTF8_OUTPUT} Expand-Archive -LiteralPath ${psQuote(zipPath)} -DestinationPath ${psQuote(destDir)} -Force`
}
