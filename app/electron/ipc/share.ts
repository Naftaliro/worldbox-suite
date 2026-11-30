// World sharing IPC: "Share world" packs a slot into a .wbshare file, "Import shared world" reads
// one (picked in a dialog, so the page never names a path), shows what's in it and puts it in a
// slot through the slots worker (snapshot first). The mods it was played with can become a
// profile bound to that slot.

import { app, dialog, ipcMain, type BrowserWindow } from 'electron'
import { readFileSync, statSync, writeFileSync, mkdtempSync, rmSync } from 'fs'
import { join, basename } from 'path'
import { tmpdir } from 'os'
import { randomUUID } from 'crypto'
import { slotDir, MAX_SLOT_NUMBER } from '../../shared/wbox/slots'
import { dirs, importWorldFile, writeGuard } from './slots'
import { shareModsSnapshot, enabledModUids, profileFromShare } from './mods'
import { buildShare, openShare, modDiff, SHARE_EXT, type ModDiff, type OpenedShare, type ShareInfo } from './shareCore'

/** Biggest .wbshare read (a giant world's map.wbox is a few MB) */
const MAX_SHARE_BYTES = 600 * 1024 * 1024

export interface SharePreview {
  token: string
  file: string
  info: ShareInfo
  /** preview image as a data: URL ('' when the share has none) */
  image: string
  /** compared with the mods switched on here; null without a game */
  diff: ModDiff | null
}

type Res<T = Record<string, never>> = ({ success: true } & T) | { success: false; message: string; code?: string }

const opened = new Map<string, { share: OpenedShare; file: string }>()

function slotNumber(v: unknown): number {
  if (typeof v !== 'number' || !Number.isInteger(v) || v < 1 || v > MAX_SLOT_NUMBER) throw new Error('Not a save slot')
  return v
}

function safeName(name: string): string {
  return name.replace(/[<>:"/\\|?*\u0000-\u001f]+/g, '_').trim().slice(0, 60) || 'world'
}

const failed = (e: unknown): { success: false; message: string } => ({ success: false, message: (e as Error)?.message ?? String(e) })

export function setupShareHandlers(getWindow: () => BrowserWindow | null) {
  ipcMain.handle('share:export', async (_e, slot: unknown): Promise<Res<{ path: string; name: string }>> => {
    try {
      const s = slotNumber(slot)
      const { savesDir } = await dirs()
      const mods = await shareModsSnapshot(`slot:save${s}`)
      const { zip, info } = buildShare({ slotDir: slotDir(savesDir, s), appVersion: app.getVersion(), profile: mods?.profile ?? null, mods: mods?.enabled ?? [] })
      const win = getWindow()
      const pick = win ? await dialog.showSaveDialog(win, { title: `Share ${info.world.name}`, defaultPath: `${safeName(info.world.name)}.${SHARE_EXT}`, filters: [{ name: 'Shared WorldBox world', extensions: [SHARE_EXT] }] }) : null
      if (!pick || pick.canceled || !pick.filePath) return { success: false, message: '', code: 'canceled' }
      writeFileSync(pick.filePath, zip)
      return { success: true, path: pick.filePath, name: info.world.name }
    } catch (e) {
      return failed(e)
    }
  })

  ipcMain.handle('share:pick', async (): Promise<Res<SharePreview>> => {
    try {
      const win = getWindow()
      const pick = win ? await dialog.showOpenDialog(win, { title: 'Import a shared world', properties: ['openFile'], filters: [{ name: 'Shared WorldBox world', extensions: [SHARE_EXT, 'zip'] }] }) : null
      const file = pick && !pick.canceled ? pick.filePaths[0] : null
      if (!file) return { success: false, message: '', code: 'canceled' }
      if (statSync(file).size > MAX_SHARE_BYTES) return { success: false, message: 'That file is too big to be a shared world.' }
      const share = openShare(readFileSync(file))
      const token = randomUUID()
      opened.clear() // only the latest pick is kept
      opened.set(token, { share, file })
      const here = await enabledModUids()
      return {
        success: true,
        token,
        file: basename(file),
        info: share.info,
        image: share.preview ? `data:image/png;base64,${share.preview.toString('base64')}` : '',
        diff: here ? modDiff(share.info, here) : null,
      }
    } catch (e) {
      return failed(e)
    }
  })

  ipcMain.handle('share:import', async (_e, token: unknown, slot: unknown, confirmRunning: unknown, useMods: unknown): Promise<Res<{ name: string; profile?: string; snapshot: string | null }>> => {
    let tmp: string | null = null
    try {
      const s = slotNumber(slot)
      const got = typeof token === 'string' ? opened.get(token) : undefined
      if (!got) return { success: false, message: 'Pick the shared world again.' }
      const block = await writeGuard([s], confirmRunning)
      if (block) return block
      tmp = mkdtempSync(join(tmpdir(), 'wbshare-'))
      const file = join(tmp, 'map.wbox')
      writeFileSync(file, got.share.map)
      const res = await importWorldFile(s, file)
      let profile: string | undefined
      if (useMods === true) {
        const info = got.share.info
        const mods = info.profile?.mods.length ? info.profile.mods : info.mods.map(m => m.uid)
        const p = await profileFromShare(info.profile?.name || info.world.name, mods, `slot:save${s}`)
        if (p.success) profile = p.profile
      }
      opened.delete(token as string)
      return { success: true, name: res.name || got.share.info.world.name, profile, snapshot: res.snapshot }
    } catch (e) {
      return failed(e)
    } finally {
      if (tmp) try { rmSync(tmp, { recursive: true, force: true }) } catch { /* temp folder */ }
    }
  })
}
