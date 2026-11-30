// How a Map Editor material turns one tile into another. Pure (no Node, no Electron): the page
// paints with it and the main process builds the palette from it.

import type { Material } from './mapEditorTypes'

// Biome ids seen in real game saves (the game's own names: "corrupted", not "corruption")
export const BIOMES = [
  'grass', 'savanna', 'jungle', 'desert', 'permafrost', 'swamp', 'enchanted', 'corrupted', 'infernal',
  'candy', 'crystal', 'maple', 'birch', 'flower', 'clover', 'garlic', 'celestial', 'mushroom',
  'wasteland', 'lemon', 'rocklands',
] as const

// Roads, fields and walls go on top of land. wall_ancient/green/wild are the game's ruined walls
// (WorldRelics ages walls into them)
export const TOPS = ['road', 'field', 'wall_order', 'wall_iron', 'wall_ancient', 'wall_green', 'wall_wild'] as const

export const TOP_BASES = ['sand', 'soil_low', 'soil_high', 'hills'] as const
const TOP_BASE_SET = new Set<string>(TOP_BASES)
// fields are farmland: not on hills
const FIELD_BASE_SET = new Set<string>(['sand', 'soil_low', 'soil_high'])

/** The ground part of a tile name: "soil_high:grass_high" -> "soil_high" */
export function tileBase(name: string): string {
  const i = name.indexOf(':')
  return i < 0 ? name : name.slice(0, i)
}

export function isWaterName(name: string): boolean {
  return name.includes('ocean') || name.includes('water')
}

export function isLavaName(name: string): boolean {
  return name.startsWith('lava')
}

/**
 * The tile a material turns `old` into, or null to leave the tile alone.
 * - tile: exactly that tile
 * - biome: on high soil it stays high (soil_high:grass_high), anywhere else it becomes low soil
 *   with the biome, so painting grass on the sea makes land
 * - top: road/field/wall on sand, soil or hills (fields not on hills); water, mountains and lava
 *   are left alone
 * - bare: strips the biome, road or wall, leaving the ground under it
 */
export function resolveMaterial(m: Material, old: string): string | null {
  switch (m.kind) {
    case 'tile': return m.tile
    case 'biome': {
      const base = tileBase(old)
      return base === 'soil_high' ? `soil_high:${m.biome}_high` : `soil_low:${m.biome}_low`
    }
    case 'top': {
      const base = tileBase(old)
      const ok = m.top === 'field' ? FIELD_BASE_SET.has(base) : TOP_BASE_SET.has(base)
      return ok ? `${base}:${m.top}` : null
    }
    case 'bare': return tileBase(old)
  }
}

export function materialKey(m: Material): string {
  switch (m.kind) {
    case 'tile': return m.tile
    case 'biome': return `biome:${m.biome}`
    case 'top': return `top:${m.top}`
    case 'bare': return 'bare'
  }
}
