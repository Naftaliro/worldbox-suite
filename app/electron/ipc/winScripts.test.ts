import { describe, it, expect } from 'vitest'
import { execFileSync } from 'child_process'
import { mkdtempSync, mkdirSync, writeFileSync, readFileSync, existsSync, copyFileSync, openSync, readSync, closeSync, readdirSync } from 'fs'
import { tmpdir } from 'os'
import { join } from 'path'
import {
  batText, updateScript, updaterWindowCommand, uninstallerFor, installerUpdateArgs, isNsisInstaller,
  RELEASE_SIGNER, signatureQueryScript, signedByUs, folderSignaturesScript, updatePackageProblem, expandArchiveScript,
  installerTrust, installerProblem,
  ARTIFACT_SIGNING_EKU, CODE_SIGNING_EKU, PS_UTF8_OUTPUT, psJson, APP_EXE_NAME, type SignatureInfo,
} from './winScripts'

describe('batText', () => {
  it('doubles % so cmd keeps it', () => {
    expect(batText('C:\\100% done\\%PATH%')).toBe('C:\\100%% done\\%%PATH%%')
  })
})

describe('updateScript', () => {
  const out = updateScript({
    sourceDir: "C:\\Users\\O'Neil 100%\\extracted",
    appExe: 'C:\\Users\\Łukasz!\\WorldBox Studio\\WorldBox Studio.exe',
    relaunch: true,
  })

  it('switches to UTF-8 before the first path and never turns on delayed expansion', () => {
    expect(out.indexOf('chcp 65001')).toBeLessThan(out.indexOf('Łukasz'))
    expect(out).not.toMatch(/delayedexpansion/i)
  })

  it('only copies the folder the app already checked, escaping % for cmd', () => {
    expect(out).toContain('set "SRC=C:\\Users\\O\'Neil 100%%\\extracted"')
    expect(out).toContain('if not exist "%SRC%\\WorldBox Studio.exe" goto failed')
    expect(out).not.toMatch(/Expand-Archive|powershell/i)
  })

  it('waits for the app and stops with an error instead of claiming success', () => {
    expect(out).toContain('tasklist /FI "IMAGENAME eq WorldBox Studio.exe"')
    expect(out).toContain('robocopy "%SRC%" "C:\\Users\\Łukasz!\\WorldBox Studio"')
    expect(out).toContain('if errorlevel 1 goto failed')
    expect(out.indexOf(':failed')).toBeGreaterThan(out.indexOf('exit /b 0'))
    expect(out).toContain('github.com/Naftaliro/worldbox-suite/releases/latest')
  })

  it('starts the app again only for Restart', () => {
    expect(out).toContain('start "" "C:\\Users\\Łukasz!\\WorldBox Studio\\WorldBox Studio.exe"')
    const onQuit = updateScript({ sourceDir: 'C:\\x', appExe: 'C:\\a\\WorldBox Studio.exe', relaunch: false })
    expect(onQuit).not.toContain('start ""')
  })
})

describe('updaterWindowCommand', () => {
  it('only reaches the script path through a variable', () => {
    const cmd = updaterWindowCommand('C:\\Program Files (x86)\\a & b\\u.bat')
    expect(cmd.args).not.toContain('C:\\')
    expect(cmd.env).toEqual({ WBS_UPDATER: 'C:\\Program Files (x86)\\a & b\\u.bat' })
  })
})

describe('installer updates', () => {
  it('finds the uninstaller electron-builder puts next to the installed exe', () => {
    expect(uninstallerFor('C:\\Users\\Me\\AppData\\Local\\Programs\\worldbox-studio\\WorldBox Studio.exe'))
      .toBe('C:\\Users\\Me\\AppData\\Local\\Programs\\worldbox-studio\\Uninstall WorldBox Studio.exe')
  })

  it('runs the installer silently as an update, restarting the app only for Restart', () => {
    expect(installerUpdateArgs(true)).toEqual(['/S', '--updated', '--force-run'])
    expect(installerUpdateArgs(false)).toEqual(['/S', '--updated'])
  })

  const pe = (extra = '') => {
    const b = Buffer.alloc(0x200 + extra.length)
    b.write('MZ', 0, 'latin1')
    b.writeUInt32LE(0x80, 0x3c)
    b.write('PE\0\0', 0x80, 'latin1')
    b.write(extra, 0x200, 'latin1')
    return b
  }

  it('only takes a Windows program that is an NSIS installer', () => {
    expect(isNsisInstaller(pe('\xef\xbe\xad\xdeNullsoftInst'))).toBe(true)
    expect(isNsisInstaller(pe())).toBe(false)
    expect(isNsisInstaller(Buffer.from('PK\x03\x04NullsoftInst', 'latin1'))).toBe(false)
    expect(isNsisInstaller(Buffer.from('MZ'))).toBe(false)
  })

  // what an Artifact Signing signature on a release looks like (city and state made up)
  const ours: SignatureInfo = {
    status: 'Valid', signer: RELEASE_SIGNER, timestamped: true,
    subject: [`CN=${RELEASE_SIGNER}`, `O=${RELEASE_SIGNER}`, 'L=Springfield', 'S=Oregon', 'C=US'],
    issuer: 'Microsoft ID Verified CS EOC CA 03',
    eku: [CODE_SIGNING_EKU, ARTIFACT_SIGNING_EKU, '1.3.6.1.4.1.311.97.990309390.766961637.194916062.941502583'],
  }

  it('only runs an installer Windows says is validly signed by the release signer', () => {
    expect(signedByUs(ours)).toBe(true)
    for (const issuer of ['Microsoft ID Verified CS AOC CA 01', 'Microsoft ID Verified CS AOC CA 04', 'Microsoft ID Verified CS EOC CA 02']) {
      expect(signedByUs({ ...ours, issuer })).toBe(true)
    }
    expect(signedByUs({ ...ours, signer: 'Someone Else' })).toBe(false)
    expect(signedByUs({ ...ours, status: 'HashMismatch' })).toBe(false)
    expect(signedByUs({ ...ours, status: 'NotTrusted' })).toBe(false)
    expect(signedByUs({ status: 'NotSigned', signer: '' })).toBe(false)
  })

  it('checks more than the name', () => {
    expect(signedByUs({ ...ours, timestamped: false })).toBe(false)
    expect(signedByUs({ ...ours, issuer: 'DigiCert Trusted G4 Code Signing RSA4096 SHA384 2021 CA1' })).toBe(false)
    expect(signedByUs({ ...ours, issuer: 'Evil CA Microsoft ID Verified CS EOC CA 01' })).toBe(false)
    expect(signedByUs({ ...ours, subject: [`CN=${RELEASE_SIGNER}`, 'O=Someone Else Ltd'] })).toBe(false)
    expect(signedByUs({ ...ours, subject: [`CN=${RELEASE_SIGNER}`] })).toBe(false)
    expect(signedByUs({ ...ours, subject: [`CN=${RELEASE_SIGNER} Jr`, `O=${RELEASE_SIGNER}`] })).toBe(false)
    expect(signedByUs({ ...ours, eku: [CODE_SIGNING_EKU] })).toBe(false)
    expect(signedByUs({ ...ours, eku: [ARTIFACT_SIGNING_EKU] })).toBe(false)
    expect(signedByUs({ status: 'Valid', signer: RELEASE_SIGNER })).toBe(false)
  })

  it("escapes ' in the path for powershell", () => {
    expect(signatureQueryScript("C:\\Users\\O'Brien\\setup.exe")).toContain("-LiteralPath 'C:\\Users\\O''Brien\\setup.exe'")
    expect(folderSignaturesScript("C:\\Users\\O'Brien\\extracted")).toContain("-LiteralPath 'C:\\Users\\O''Brien\\extracted'")
    expect(expandArchiveScript("C:\\Users\\O'Neil\\update.zip", 'C:\\x')).toContain("Expand-Archive -LiteralPath 'C:\\Users\\O''Neil\\update.zip' -DestinationPath 'C:\\x' -Force")
  })

  describe('portable update package', () => {
    const exe = `C:\\update\\extracted\\${APP_EXE_NAME}`
    const file = (name: string, sig: Partial<SignatureInfo>): SignatureInfo => ({ status: 'NotSigned', signer: '', ...sig, path: `C:\\update\\extracted\\${name}` })

    it('goes in when the exe is ours and nothing else has a broken signature', () => {
      expect(updatePackageProblem([file(APP_EXE_NAME, ours), file('ffmpeg.dll', {}), file('d3dcompiler_47.dll', { status: 'Valid', signer: 'Microsoft Corporation' })], exe)).toBeNull()
      expect(updatePackageProblem([{ ...ours, path: 'c:\\UPDATE\\extracted\\worldbox studio.exe' }], exe)).toBeNull()
    })

    it("stops when the exe isn't there, isn't ours, or something was changed after signing", () => {
      expect(updatePackageProblem([file('ffmpeg.dll', {})], exe)).toMatch(/doesn't have WorldBox Studio.exe/)
      expect(updatePackageProblem([file(APP_EXE_NAME, {})], exe)).toMatch(/isn't signed by/)
      expect(updatePackageProblem([file(APP_EXE_NAME, { ...ours, status: 'HashMismatch' })], exe)).toMatch(/isn't signed by/)
      expect(updatePackageProblem([file(APP_EXE_NAME, ours), file('libEGL.dll', { status: 'HashMismatch', signer: 'Google LLC' })], exe)).toMatch(/libEGL.dll .* broken signature \(HashMismatch\)/)
      expect(updatePackageProblem([], exe)).not.toBeNull()
    })

    it('finds the exe by where it is in the unpacked folder, whatever letters the path has', () => {
      const root = 'C:\\Users\\Jürgen\\AppData\\Local\\worldbox-studio-update\\extracted'
      const sig = { ...ours, path: 'C:\\Users\\J\uFFFDrgen\\AppData\\Local\\worldbox-studio-update\\extracted\\WorldBox Studio.exe', rel: APP_EXE_NAME }
      expect(updatePackageProblem([sig], `${root}\\${APP_EXE_NAME}`, root)).toBeNull()
      expect(updatePackageProblem([{ ...sig, rel: `resources\\${APP_EXE_NAME}` }], `${root}\\${APP_EXE_NAME}`, root)).toMatch(/doesn't have/)
    })
  })

  it('switches PowerShell output to UTF-8 in every script whose output the app reads', () => {
    for (const script of [signatureQueryScript('C:\\a.exe'), folderSignaturesScript('C:\\a'), expandArchiveScript('C:\\a.zip', 'C:\\a')]) {
      expect(script).toContain(PS_UTF8_OUTPUT)
    }
    expect(psJson('\uFEFF{"a":1}')).toEqual({ a: 1 })
  })
})

describe.runIf(process.platform === 'win32')('signatures on Windows', () => {
  // the way the app runs them: PowerShell in a hidden console in the PC's old code page.
  // Forced to 437 here, so a console running the tests in UTF-8 can't hide a script that
  // doesn't switch its output to UTF-8 itself
  const run = (script: string) =>
    psJson(execFileSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', `[Console]::OutputEncoding = [Text.Encoding]::GetEncoding(437); ${script}`], { windowsHide: true }))
  const signature = (file: string) => run(signatureQueryScript(file)) as SignatureInfo

  it("reads everything signedByUs looks at from a signed program, and someone else's doesn't pass", () => {
    // node.exe, signed by the OpenJS Foundation
    const sig = signature(process.execPath)
    expect(sig.status).toBe('Valid')
    expect(sig.subject).toContain(`CN=${sig.signer}`)
    expect(sig.timestamped).toBe(true)
    expect(sig.eku).toContain(CODE_SIGNING_EKU)
    expect(signedByUs(sig)).toBe(false)
  }, 30000)

  it('reads an unsigned file in a folder with awkward characters', () => {
    const dir = mkdtempSync(join(tmpdir(), "wbs sig it's ü Жора 张伟-"))
    const file = join(dir, 'unsigned.ps1')
    writeFileSync(file, 'Write-Output 1\r\n')
    expect(signature(file)).toEqual({ path: file, status: 'NotSigned', signer: '', subject: [], issuer: '', timestamped: false, eku: [] })
  }, 30000)

  it('checks every program in an unpacked update and spots one changed after signing', () => {
    const dir = join(mkdtempSync(join(tmpdir(), "wbs upd it's ü-")), 'app')
    mkdirSync(join(dir, 'resources'), { recursive: true })
    copyFileSync(process.execPath, join(dir, APP_EXE_NAME))
    const tampered = readFileSync(process.execPath)
    tampered[0x2000] ^= 0xff
    writeFileSync(join(dir, 'resources', 'helper.exe'), tampered)
    const sigs = run(folderSignaturesScript(dir)) as SignatureInfo[]
    const byName = Object.fromEntries(sigs.map(s => [s.rel, s.status]))
    expect(byName).toEqual({ [APP_EXE_NAME]: 'Valid', 'resources\\helper.exe': 'HashMismatch' })
    // node.exe isn't ours, so this update wouldn't go in either way
    expect(updatePackageProblem(sigs, join(dir, APP_EXE_NAME), dir)).toMatch(/isn't signed by/)
  }, 90000)

  it('unpacks a zip into a folder with awkward characters', () => {
    const base = mkdtempSync(join(tmpdir(), "wbs zip it's ü-"))
    writeFileSync(join(base, 'a.txt'), 'x')
    execFileSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', `Compress-Archive -LiteralPath '${join(base, 'a.txt').replace(/'/g, "''")}' -DestinationPath '${join(base, 'a.zip').replace(/'/g, "''")}'`])
    execFileSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', expandArchiveScript(join(base, 'a.zip'), join(base, 'out'))])
    expect(readFileSync(join(base, 'out', 'a.txt'), 'utf-8')).toBe('x')
  }, 60000)
})

// the real thing, when a build has been made on this PC
describe.runIf(process.platform === 'win32')('installer on Windows', () => {
  const release = join(__dirname, '..', '..', 'release')
  const head = (f: string) => { const b = Buffer.alloc(1024 * 1024); const fd = openSync(f, 'r'); const n = readSync(fd, b, 0, b.length, 0); closeSync(fd); return b.subarray(0, n) }
  const built = existsSync(release) ? readdirSync(release) : []
  const setup = built.find(f => /^WorldBox-Studio-Setup-[\d.]+\.exe$/i.test(f))
  const zip = built.find(f => /-win\.zip$/i.test(f))

  it.runIf(!!setup)('recognises the real installer', () => {
    expect(isNsisInstaller(head(join(release, setup!)))).toBe(true)
  })
  it.runIf(!!zip)('and not the portable zip or the app exe', () => {
    expect(isNsisInstaller(head(join(release, zip!)))).toBe(false)
    const exe = join(release, 'win-unpacked', APP_EXE_NAME)
    if (existsSync(exe)) expect(isNsisInstaller(head(exe))).toBe(false)
  })
})

describe('unsigned builds: installerTrust / installerProblem', () => {
  const ours: SignatureInfo = {
    status: 'Valid',
    signer: RELEASE_SIGNER,
    subject: [`CN=${RELEASE_SIGNER}`, `O=${RELEASE_SIGNER}`, 'L=Somewhere'],
    issuer: 'Microsoft ID Verified CS EOC CA 01',
    timestamped: true,
    eku: ['1.3.6.1.4.1.311.97.1.0', '1.3.6.1.5.5.7.3.3'],
  }
  const unsigned: SignatureInfo = { status: 'NotSigned', signer: '' }
  const someoneElse: SignatureInfo = { ...ours, signer: 'Someone Else', subject: ['CN=Someone Else', 'O=Someone Else'] }

  it('only a plainly unsigned app trusts updates by checksum', () => {
    expect(installerTrust(unsigned)).toBe('checksum')
    expect(installerTrust(ours)).toBe('signature')
    expect(installerTrust(someoneElse)).toBe('signature')
    expect(installerTrust({ ...ours, status: 'HashMismatch' })).toBe('signature')
    expect(installerTrust({ status: 'NotSigned', signer: 'odd' })).toBe('signature')
    // a check that couldn't run never loosens anything
    expect(installerTrust(null)).toBe('signature')
  })

  it('a signed app needs the update signed by us, whatever the checksum says', () => {
    expect(installerProblem('signature', ours, 'match')).toBeNull()
    expect(installerProblem('signature', ours, 'missing')).toBeNull()
    expect(installerProblem('signature', unsigned, 'match')).toMatch(/isn't signed by/)
    expect(installerProblem('signature', someoneElse, 'match')).toMatch(/isn't signed by/)
    expect(installerProblem('signature', null, 'match')).toMatch(/Couldn't check/)
  })

  it('a checksum that does not match always stops it, even signed', () => {
    expect(installerProblem('signature', ours, 'mismatch')).toMatch(/checksum/)
    expect(installerProblem('checksum', ours, 'mismatch')).toMatch(/checksum/)
    expect(installerProblem('checksum', unsigned, 'mismatch')).toMatch(/checksum/)
  })

  it('an unsigned app takes an unsigned update only when the checksum matches', () => {
    expect(installerProblem('checksum', unsigned, 'match')).toBeNull()
    expect(installerProblem('checksum', null, 'match')).toBeNull()
    expect(installerProblem('checksum', unsigned, 'missing')).toMatch(/doesn't list a checksum/)
    // a signed update is welcome too (that's how the app moves to signed builds)
    expect(installerProblem('checksum', ours, 'missing')).toBeNull()
  })

  it('an unsigned app refuses a download whose signature is there but broken', () => {
    expect(installerProblem('checksum', { ...ours, status: 'HashMismatch' }, 'match')).toMatch(/broken signature/)
    expect(installerProblem('checksum', { ...someoneElse, status: 'NotTrusted' }, 'match')).toMatch(/broken signature/)
    // validly signed by someone else, matching the release's checksum: the checksum is what counts
    expect(installerProblem('checksum', someoneElse, 'match')).toBeNull()
  })
})
