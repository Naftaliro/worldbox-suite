// .wbshare: one file to hand a world to a friend. A zip holding the slot's map.wbox, map.meta and
// previews, plus share.json (which mods it was played with) and a readme. No Electron here.

import { existsSync, readFileSync } from 'fs'
import { join } from 'path'
import { inflateSync, constants as zc } from 'zlib'
import { SLOT_FILES } from '../../shared/wbox/slots'
import { readZip, writeZip, type ZipEntry } from './zipLite'

export const SHARE_EXT = 'wbshare'
export const SHARE_FORMAT = 1

export interface ShareMod {
  uid: string
  name: string
  version: string
  suite: boolean
}

export interface ShareInfo {
  format: number
  world: { name: string; year?: number; width?: number; height?: number; kingdoms?: number; units?: number }
  sharedAt: string
  /** "WorldBox Studio 1.0.0" */
  app: string
  /** The mod profile the world was bound to when shared, if any */
  profile: { name: string; mods: string[]; builtIn: boolean } | null
  /** Mods switched on when it was shared */
  mods: ShareMod[]
}

export interface BuildShareInput {
  slotDir: string
  appVersion: string
  profile: ShareInfo['profile']
  mods: ShareMod[]
  now?: Date
}

function readJson(path: string): Record<string, unknown> | null {
  try { return JSON.parse(readFileSync(path, 'utf8')) } catch { return null }
}

export function buildShare(input: BuildShareInput): { zip: Buffer; info: ShareInfo } {
  const map = join(input.slotDir, SLOT_FILES.map)
  if (!existsSync(map)) throw new Error('That slot is empty.')
  const meta = readJson(join(input.slotDir, SLOT_FILES.meta)) ?? {}
  const ms = (meta.mapStats ?? {}) as Record<string, unknown>
  const info: ShareInfo = {
    format: SHARE_FORMAT,
    world: {
      name: String(ms.name ?? 'A WorldBox world').slice(0, 80),
      year: num(ms.history_current_year),
      width: num(meta.width),
      height: num(meta.height),
      kingdoms: num(meta.kingdoms),
      units: num(meta.units),
    },
    sharedAt: (input.now ?? new Date()).toISOString(),
    app: `WorldBox Studio ${input.appVersion}`,
    profile: input.profile,
    mods: input.mods,
  }
  const entries: ZipEntry[] = [{ name: 'map.wbox', data: readFileSync(map) }]
  for (const f of [SLOT_FILES.meta, SLOT_FILES.preview, SLOT_FILES.previewSmall]) {
    const p = join(input.slotDir, f)
    if (existsSync(p)) entries.push({ name: f, data: readFileSync(p) })
  }
  entries.push({ name: 'share.json', data: Buffer.from(JSON.stringify(info, null, 2), 'utf8') })
  entries.push({ name: 'readme.txt', data: Buffer.from(readme(info), 'utf8') })
  return { zip: writeZip(entries, input.now), info }
}

function readme(info: ShareInfo): string {
  const lines = [
    `${info.world.name}: a shared WorldBox world`,
    '',
    'To play it: open WorldBox Studio, go to Save Slots, click "Import shared world" and pick this file.',
    'Studio puts it in the slot you choose (keeping a snapshot of what was there) and can switch on the mods it was played with.',
    '',
    'Without WorldBox Studio: unzip it and copy map.wbox, map.meta and the preview images into a folder named',
    'saveN (N = an empty slot number) inside WorldBox\'s saves folder.',
    '',
    info.profile ? `Mod profile: ${info.profile.name}` : 'Mod profile: none bound',
    'Mods it was played with:',
    ...(info.mods.length ? info.mods.map(m => `  - ${m.name}${m.version ? ` ${m.version}` : ''}${m.suite ? ' (WorldBox Suite)' : ''}`) : ['  (none)']),
    '',
    `Shared ${info.sharedAt.slice(0, 10)} with ${info.app}.`,
  ]
  return lines.join('\r\n') + '\r\n'
}

export interface OpenedShare {
  info: ShareInfo
  /** map.wbox exactly as shared */
  map: Buffer
  meta: Buffer | null
  preview: Buffer | null
}

/** Read and check a .wbshare: the files we expect, a world that unpacks, and a sane share.json */
export function openShare(buf: Buffer): OpenedShare {
  const files = readZip(buf, { maxEntries: 16 })
  const map = files.get('map.wbox')
  if (!map) throw new Error("That file isn't a shared world (no map.wbox in it).")
  // a world: zlib JSON that starts like one (the slot import parses and checks it fully)
  let head: string
  try {
    // only the start: the slot import unpacks and checks the whole world
    head = inflateSync(map.subarray(0, 4096), { finishFlush: zc.Z_SYNC_FLUSH }).subarray(0, 64).toString('utf8')
  } catch {
    throw new Error("The world inside isn't a WorldBox save.")
  }
  if (!/^\s*\{/.test(head)) throw new Error("The world inside isn't a WorldBox save.")
  const raw = files.get('share.json')
  let parsed: Record<string, unknown> = {}
  if (raw) {
    try { parsed = JSON.parse(raw.toString('utf8')) } catch { throw new Error('The shared world\'s details (share.json) are damaged.') }
  }
  const info = cleanInfo(parsed)
  if (info.format > SHARE_FORMAT) throw new Error('That world was shared by a newer WorldBox Studio. Update the app to open it.')
  return { info, map, meta: files.get(SLOT_FILES.meta) ?? null, preview: files.get(SLOT_FILES.previewSmall) ?? files.get(SLOT_FILES.preview) ?? null }
}

function num(v: unknown): number | undefined {
  const n = typeof v === 'number' ? v : Number(v)
  return Number.isFinite(n) ? n : undefined
}

const str = (v: unknown, max: number) => (typeof v === 'string' ? v.slice(0, max) : '')

/** Whatever share.json says, as data we trust the shape of */
export function cleanInfo(v: Record<string, unknown>): ShareInfo {
  const w = (v.world && typeof v.world === 'object' ? v.world : {}) as Record<string, unknown>
  const p = v.profile && typeof v.profile === 'object' ? (v.profile as Record<string, unknown>) : null
  const mods = Array.isArray(v.mods) ? v.mods : []
  return {
    format: num(v.format) ?? 1,
    world: { name: str(w.name, 80) || 'A shared world', year: num(w.year), width: num(w.width), height: num(w.height), kingdoms: num(w.kingdoms), units: num(w.units) },
    sharedAt: str(v.sharedAt, 40),
    app: str(v.app, 60),
    profile: p ? { name: str(p.name, 60), mods: (Array.isArray(p.mods) ? p.mods : []).filter((m): m is string => typeof m === 'string').map(m => m.slice(0, 120)).slice(0, 300), builtIn: !!p.builtIn } : null,
    mods: mods.slice(0, 300).filter(m => m && typeof m === 'object').map(m => {
      const r = m as Record<string, unknown>
      return { uid: str(r.uid, 120), name: str(r.name, 80), version: str(r.version, 30), suite: !!r.suite }
    }).filter(m => m.uid),
  }
}

export interface ModDiff {
  /** played with, not switched on here */
  missing: ShareMod[]
  /** switched on here, not in the shared world */
  extra: string[]
}

export function modDiff(info: ShareInfo, enabledHere: string[]): ModDiff {
  const here = new Set(enabledHere)
  const theirs = new Set(info.mods.map(m => m.uid))
  return {
    missing: info.mods.filter(m => !here.has(m.uid)),
    extra: enabledHere.filter(u => !theirs.has(u)),
  }
}
