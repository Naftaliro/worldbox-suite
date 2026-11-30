// "Check & repair" for worlds the game can't load any more.
//
// A save names game assets by id: every unit's `asset_id`, every subspecies' `species_id` (an actor
// asset), every item's `asset_id` and every building's `asset_id`. When an id isn't in the game's
// libraries the load fails: a subspecies whose species asset is missing throws in
// Subspecies.recalcBaseStats and the game falls back to a fresh world. That happens when a world
// was played with a mod (ModernAge's vehicles, ApexFactions' Wardens, a Workshop creature mod) and
// that mod is switched off or uninstalled later.
//
// checkWorld() lists every id the current setup doesn't know, grouped by the mod that provides it
// when one is installed (so the friendly fix is "turn that mod back on"). repairWorld() removes the
// content as a last resort: the units, their subspecies (and families), the items, the buildings,
// with every reference to them cleared, so verifySave() stays clean.

import { removeUnits } from './edit'
import type { SaveData } from './types'

type Rec = Record<string, unknown>

export type AssetKind = 'actor' | 'item' | 'building'

/** What decides whether an id loads, and which installed mod (if any) provides it */
export interface AssetCatalog {
  /** True when the game itself, or a mod that is switched on, provides this asset */
  isKnown(kind: AssetKind, id: string): boolean
  /** The installed mod whose code mentions this id (on or off), when there is one */
  providerOf?(kind: AssetKind, id: string): string | null
}

export interface MissingAsset {
  kind: AssetKind
  id: string
  /** Installed mod that provides it (switched off), or null when nothing installed does */
  mod: string | null
  units: number
  subspecies: number
  items: number
  buildings: number
}

export interface WorldCheck {
  missing: MissingAsset[]
  /** Mods this world needs that are switched off, with what depends on them */
  modsOff: { mod: string; ids: string[]; units: number; subspecies: number; items: number; buildings: number }[]
  /** Totals that a repair would remove */
  totals: { units: number; subspecies: number; items: number; buildings: number; families: number }
  /** True when the world should load as it is */
  ok: boolean
}

const list = <T = Rec>(data: SaveData, key: string): T[] => (((data as Rec)[key] as T[] | undefined) ?? [])

function missingKey(kind: AssetKind, id: string): string {
  return `${kind}:${id}`
}

interface Plan {
  missing: Map<string, MissingAsset>
  units: Set<number>
  subspecies: Set<number>
  items: Set<number>
  buildings: Set<number>
  families: Set<number>
}

function plan(data: SaveData, catalog: AssetCatalog): Plan {
  const missing = new Map<string, MissingAsset>()
  const note = (kind: AssetKind, id: string): MissingAsset => {
    const k = missingKey(kind, id)
    let m = missing.get(k)
    if (!m) {
      m = { kind, id, mod: catalog.providerOf?.(kind, id) ?? null, units: 0, subspecies: 0, items: 0, buildings: 0 }
      missing.set(k, m)
    }
    return m
  }
  const known = new Map<string, boolean>()
  const isKnown = (kind: AssetKind, id: unknown): boolean => {
    if (typeof id !== 'string' || !id) return true // nothing to look up; the game handles empty ids itself
    const k = missingKey(kind, id)
    let v = known.get(k)
    if (v === undefined) known.set(k, (v = catalog.isKnown(kind, id)))
    return v
  }

  const subspecies = new Set<number>()
  const speciesOf = new Map<number, string>()
  for (const s of list(data, 'subspecies')) {
    speciesOf.set(s.id as number, String(s.species_id ?? ''))
    if (!isKnown('actor', s.species_id)) {
      subspecies.add(s.id as number)
      note('actor', s.species_id as string).subspecies++
    }
  }
  const units = new Set<number>()
  for (const a of list(data, 'actors_data')) {
    if (!isKnown('actor', a.asset_id)) {
      units.add(a.id as number)
      note('actor', a.asset_id as string).units++
    } else if (typeof a.subspecies === 'number' && subspecies.has(a.subspecies)) {
      // a known creature filed under a subspecies whose species is gone can't be rebuilt either
      units.add(a.id as number)
      note('actor', speciesOf.get(a.subspecies) ?? '').units++
    }
  }
  const items = new Set<number>()
  for (const it of list(data, 'items')) {
    if (!isKnown('item', it.asset_id)) {
      items.add(it.id as number)
      note('item', it.asset_id as string).items++
    }
  }
  const buildings = new Set<number>()
  for (const b of list(data, 'buildings')) {
    if (!isKnown('building', b.asset_id)) {
      buildings.add(b.id as number)
      note('building', b.asset_id as string).buildings++
    }
  }
  const families = new Set<number>()
  for (const f of list(data, 'families')) if (typeof f.subspecies_id === 'number' && subspecies.has(f.subspecies_id)) families.add(f.id as number)
  return { missing, units, subspecies, items, buildings, families }
}

/** What a world needs that the current setup doesn't have. Read-only. */
export function checkWorld(data: SaveData, catalog: AssetCatalog): WorldCheck {
  const p = plan(data, catalog)
  const missing = [...p.missing.values()].sort((a, b) => (b.units + b.subspecies + b.items + b.buildings) - (a.units + a.subspecies + a.items + a.buildings))
  const byMod = new Map<string, WorldCheck['modsOff'][number]>()
  for (const m of missing) {
    if (!m.mod) continue
    let e = byMod.get(m.mod)
    if (!e) byMod.set(m.mod, (e = { mod: m.mod, ids: [], units: 0, subspecies: 0, items: 0, buildings: 0 }))
    e.ids.push(m.id)
    e.units += m.units
    e.subspecies += m.subspecies
    e.items += m.items
    e.buildings += m.buildings
  }
  return {
    missing,
    modsOff: [...byMod.values()],
    totals: { units: p.units.size, subspecies: p.subspecies.size, items: p.items.size, buildings: p.buildings.size, families: p.families.size },
    ok: missing.length === 0,
  }
}

export interface RepairResult {
  units: number
  subspecies: number
  items: number
  buildings: number
  families: number
}

/**
 * Remove everything checkWorld() reports, in place. Units go through removeUnits() (leaders,
 * lovers, plots, armies and held items are cleaned up there); their subspecies and the families of
 * those subspecies go next; items and buildings are dropped with every list that holds their ids.
 * Creator references on clans, cultures, languages and religions are history (the game keeps them
 * after a subspecies dies out) and stay.
 */
export function repairWorld(data: SaveData, catalog: AssetCatalog): RepairResult {
  const p = plan(data, catalog)
  const res: RepairResult = { units: 0, subspecies: 0, items: 0, buildings: 0, families: 0 }

  if (p.units.size) res.units = removeUnits(data, p.units)

  if (p.items.size) {
    const items = list(data, 'items')
    ;(data as Rec).items = items.filter(it => !p.items.has(it.id as number))
    res.items = items.length - list(data, 'items').length
    for (const a of list(data, 'actors_data')) {
      if (Array.isArray(a.saved_items)) {
        const kept = (a.saved_items as number[]).filter(i => !p.items.has(i))
        if (kept.length) a.saved_items = kept
        else delete a.saved_items
      }
    }
    for (const c of list(data, 'cities')) {
      const eq = c.equipment as Record<string, unknown> | undefined
      if (!eq) continue
      for (const [k, v] of Object.entries(eq)) if (Array.isArray(v)) eq[k] = (v as number[]).filter(i => !p.items.has(i))
    }
  }

  if (p.subspecies.size) {
    const subs = list(data, 'subspecies')
    ;(data as Rec).subspecies = subs.filter(s => !p.subspecies.has(s.id as number))
    res.subspecies = subs.length - list(data, 'subspecies').length
    for (const a of list(data, 'actors_data')) if (typeof a.subspecies === 'number' && p.subspecies.has(a.subspecies)) delete a.subspecies
  }

  if (p.families.size) {
    const fams = list(data, 'families')
    ;(data as Rec).families = fams.filter(f => !p.families.has(f.id as number))
    res.families = fams.length - list(data, 'families').length
    for (const a of list(data, 'actors_data')) if (typeof a.family === 'number' && p.families.has(a.family)) delete a.family
  }

  if (p.buildings.size) {
    const blds = list(data, 'buildings')
    ;(data as Rec).buildings = blds.filter(b => !p.buildings.has(b.id as number))
    res.buildings = blds.length - list(data, 'buildings').length
    for (const a of list(data, 'actors_data')) if (typeof a.homeBuildingID === 'number' && p.buildings.has(a.homeBuildingID)) delete a.homeBuildingID
  }

  if (res.units) {
    const stats = ((data as Rec).mapStats ??= {}) as Rec
    stats.population = list(data, 'actors_data').length
  }
  return res
}

/**
 * Build a catalog from plain id sets: what the game knows (its own asset ids) plus, per installed
 * mod, the ids its code mentions and whether it's switched on.
 */
export function catalogFrom(gameIds: ReadonlySet<string>, mods: { name: string; enabled: boolean; ids: ReadonlySet<string> }[]): AssetCatalog {
  return {
    isKnown: (_kind, id) => gameIds.has(id) || mods.some(m => m.enabled && m.ids.has(id)),
    providerOf: (_kind, id) => mods.find(m => !m.enabled && m.ids.has(id))?.name ?? null,
  }
}
