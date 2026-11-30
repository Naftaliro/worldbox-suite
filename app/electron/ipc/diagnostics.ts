// Errors from the window and the main process, kept for the "Copy diagnostics" button.
// Nothing is sent anywhere: the report goes to the clipboard for the user to paste.

import { ipcMain, app, clipboard } from 'electron'
import os from 'os'
import { loadSettings } from './appSettings'

const MAX_ERRORS = 50
const errors: { at: string; where: string; message: string }[] = []

export function recordError(where: string, message: string) {
  errors.push({ at: new Date().toISOString(), where: String(where).slice(0, 100), message: String(message).slice(0, 4000) })
  if (errors.length > MAX_ERRORS) errors.splice(0, errors.length - MAX_ERRORS)
}

// The user's home folder shows up in paths; it's swapped for ~ so a pasted report doesn't
// carry their account name
export function scrubHome(text: string, home = os.homedir()): string {
  if (!home) return text
  const variants = [home, home.replace(/\\/g, '/')]
  return variants.reduce((t, h) => t.split(h).join('~'), text)
}

export function diagnosticsReport(): string {
  const s = loadSettings()
  const lines = [
    `WorldBox Studio ${app.getVersion()}`,
    `${process.platform} ${os.release()} ${process.arch}, Electron ${process.versions.electron}`,
    `packaged: ${app.isPackaged}`,
    `settings: autoUpdate=${s.autoUpdate} launchVia=${s.launchVia} gameDir=${s.gameDir ? 'set' : 'detect'} legacy=${s.legacyHandled ?? '-'}`,
    '',
    errors.length ? 'Recent errors:' : 'No errors recorded.',
    ...errors.map(e => `[${e.at}] ${e.where}: ${e.message}`),
  ]
  return scrubHome(lines.join('\n'))
}

export function setupDiagnosticsHandlers() {
  ipcMain.on('diagnostics:reportError', (_event, where: unknown, message: unknown) => recordError(String(where), String(message)))
  ipcMain.handle('diagnostics:copy', () => {
    clipboard.writeText(diagnosticsReport())
    return true
  })
  process.on('uncaughtException', (err) => recordError('main', `${err.message}\n${err.stack || ''}`))
  process.on('unhandledRejection', (reason) => recordError('main (promise)', String((reason as Error)?.stack || reason)))
}
