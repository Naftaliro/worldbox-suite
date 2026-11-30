// The window's side of legacy.ts: find the old install, show what cleaning it up would do,
// and do it only when the user presses the button.

import { ipcMain, app, shell } from 'electron'
import { execFile } from 'child_process'
import { existsSync, readFileSync, readdirSync, rmSync } from 'fs'
import { join } from 'path'
import { detectLegacy, planCleanup, applyCleanup, describeAction, type LegacyDeps } from './legacy'
import { loadSettings, saveSettings } from './appSettings'

// Electron throws when Windows can't say where the Desktop is (a broken OneDrive redirect, a
// profile without one); detection must still work, so fall back to the usual place
function desktopDir(): string {
  try { return app.getPath('desktop') } catch { return join(process.env.USERPROFILE || app.getPath('home'), 'Desktop') }
}

function realDeps(): LegacyDeps {
  return {
    env: process.env,
    desktopDir: desktopDir(),
    programsDir: join(process.env.APPDATA || '', 'Microsoft', 'Windows', 'Start Menu', 'Programs'),
    exists: existsSync,
    readText: p => { try { return readFileSync(p, 'utf-8') } catch { return null } },
    listDir: p => readdirSync(p),
    remove: p => rmSync(p, { recursive: true, force: true }),
    schtasks: args => new Promise(resolve => {
      execFile('schtasks.exe', args, { windowsHide: true, timeout: 20000 }, (err, stdout) => {
        const code = err ? (typeof (err as NodeJS.ErrnoException & { code?: unknown }).code === 'number' ? (err as unknown as { code: number }).code : 1) : 0
        resolve({ code, stdout: String(stdout || '') })
      })
    }),
    shortcutTarget: lnk => { try { return shell.readShortcutLink(lnk).target || null } catch { return null } },
  }
}

export async function legacyPreview(removeCode: boolean) {
  if (process.platform !== 'win32') return null
  const deps = realDeps()
  const finding = await detectLegacy(deps)
  if (!finding) return null
  const actions = planCleanup(finding, { removeCode })
  return {
    finding,
    steps: actions.map(describeAction),
    handled: loadSettings().legacyHandled ?? null,
  }
}

export function setupLegacyHandlers() {
  ipcMain.handle('legacy:detect', (_event, removeCode?: boolean) => legacyPreview(removeCode === true))

  ipcMain.handle('legacy:cleanup', async (_event, removeCode?: boolean) => {
    if (process.platform !== 'win32') return { success: false, message: 'Nothing to clean up on this system.' }
    const deps = realDeps()
    const finding = await detectLegacy(deps)
    if (!finding) return { success: true, done: [], failed: [] }
    const result = await applyCleanup(planCleanup(finding, { removeCode: removeCode === true }), deps, finding, { dryRun: false })
    const patch: Parameters<typeof saveSettings>[0] = { legacyHandled: 'cleaned' }
    if (finding.config) {
      patch.importedProfiles = finding.config.profiles
      patch.importedWorldProfiles = finding.config.worldProfiles
    }
    saveSettings(patch)
    return {
      success: result.failed.length === 0,
      done: result.done.map(describeAction),
      failed: result.failed.map(f => `${describeAction(f.action)}: ${f.error}`),
    }
  })

  ipcMain.handle('legacy:dismiss', () => { saveSettings({ legacyHandled: 'dismissed' }); return true })
}
