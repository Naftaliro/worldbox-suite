// Types shared by the Map Editor's main-process side (mapEditor*.ts) and its page.
// Type-only: the page imports this file, and it must not pull in Node.

import type { LifeEdit, LifeResult } from '../../shared/wbox/life'
export type { LifeEdit, LifeResult }

/** Where an open world came from */
export type MapSource =
  | { kind: 'slot'; slot: number }
  | { kind: 'autosave'; id: string }
  | { kind: 'template'; id: string }
  | { kind: 'file'; token: string }
  | { kind: 'blank'; widthChunks: number; heightChunks: number; fill: string }
  | { kind: 'stitched' }
  /** A world built on the page (from a picture): its tiles, ready to open */
  | { kind: 'cells'; name: string; width: number; height: number; palette: string[]; cells: Uint16Array }

export interface SourceLabel {
  kind: MapSource['kind']
  /** Short text for the title bar, e.g. "Slot 3" or "isles.wbox" */
  label: string
  slot?: number
}

/** One paintable tile in the palette panel */
export interface CatalogEntry {
  /** What gets painted: a tile name, or a biome/top key for "smart" materials */
  id: string
  label: string
  group: CatalogGroup
  /** 0xRRGGBB swatch */
  color: number
  material: Material
}

export type CatalogGroup = 'Water' | 'Ground' | 'Mountains' | 'Lava' | 'Biomes' | 'Roads & walls' | 'Pits' | 'In this world'

/**
 * What a paint tool puts down.
 * - tile: exactly this tile
 * - biome: grass/jungle/... on soil, keeping the soil's height (low/high) where there is soil
 * - top: a road, field or wall on top of whatever land is there (water and mountains are skipped)
 * - bare: strips biomes, roads and walls back to the ground under them
 */
export type Material =
  | { kind: 'tile'; tile: string }
  | { kind: 'biome'; biome: string }
  | { kind: 'top'; top: string }
  | { kind: 'bare' }

export interface KingdomInfo {
  id: number
  name: string
  /** The kingdom's color_id: an index into the game's own color library */
  colorId: number
  /** 0xRRGGBB */
  color: number
}

export interface MapOverlays {
  /** zonesW x zonesH (8x8-tile zones, y = 0 at the bottom): index into `kingdoms`, -1 for none */
  zoneOwner: Int16Array
  zonesW: number
  zonesH: number
  kingdoms: KingdomInfo[]
  /** Flat tile indices (y * width + x) of town buildings (houses, halls, docks...), not trees or plants */
  buildings: Uint32Array
  /** Flat tile indices of units */
  units: Uint32Array
}

export interface MapStatsSummary {
  name: string
  year: number
  kingdoms: number
  cities: number
  units: number
  buildings: number
}

/** A species the life tools can place */
export interface SpeciesChoice {
  id: string
  /** units of it in this world (0 = not in this world yet) */
  units: number
  /** of those, units in a kingdom */
  civ: number
  kingdoms: number
}

/** Everything the page needs to show and paint a world */
export interface MapDocument {
  docId: number
  name: string
  source: SourceLabel
  /** Tiles */
  width: number
  height: number
  palette: string[]
  /** 0xRRGGBB per palette entry */
  colors: number[]
  /** cells[y * width + x] = palette index; y = 0 is the bottom row like the game */
  cells: Uint16Array
  overlays: MapOverlays
  stats: MapStatsSummary
  /** Fire / frost tiles (shown faintly, kept valid on save) */
  fire: number
  frozen: number
  /** Living species in the world, then the game's other species (units: 0) */
  species: SpeciesChoice[]
}

/** Where to save */
export type SaveTarget =
  | { kind: 'slot'; slot: number }
  | { kind: 'file' }

export interface SaveRequest {
  docId: number
  target: SaveTarget
  /** The world's new name ('' keeps it) */
  name: string
  palette: string[]
  cells: Uint16Array
  /** The user saw the "WorldBox is running" warning and saves anyway */
  confirmRunning?: boolean
  /** Kingdoms, cities, units and lairs placed (and areas cleared) with the life tools, applied in order */
  life?: LifeEdit[]
}

export interface SaveResult {
  success: boolean
  message?: string
  /** 'game-running' / 'open-in-game' (from the slot write guard), 'changed' (the slot was saved by something else since it was opened) */
  code?: string
  canceled?: boolean
  /** Where it went, for the message */
  where?: string
  slot?: number
  /** Folder of the snapshot taken of the slot's old files */
  snapshot?: string | null
  removedStats?: boolean
  /** The document now belongs to this source (saving to another slot moves it there) */
  source?: SourceLabel
  /** verifySave problems that were found (the save is refused when there are any) */
  problems?: string[]
  /** What the life edits did (only when there were some) */
  life?: LifeResult
  /** The world as saved, when life edits changed what's on it (the page reloads it) */
  doc?: MapDocument
}

export interface SlotChoice {
  slot: number
  occupied: boolean
  name: string
  size: string
  modifiedMs?: number
  /** 32x32 preview as a data: URL ('' when none) */
  thumb: string
}

export interface AutosaveChoice {
  id: string
  name: string
  size: string
  modifiedMs: number
  thumb: string
}

export interface TemplateChoice {
  id: string
  name: string
  description: string
  /** small preview as a data: URL */
  thumb: string
}

export interface OpenChoices {
  savesDir: string
  slots: SlotChoice[]
  autosaves: AutosaveChoice[]
  templates: TemplateChoice[]
  /** Slot listing failed (no saves folder yet...) */
  problem?: string
}

/** A world picked for stitching */
export type StitchSource =
  | { kind: 'slot'; slot: number }
  | { kind: 'autosave'; id: string }
  | { kind: 'template'; id: string }
  | { kind: 'file'; token: string }

export interface StitchRequest {
  sources: StitchSource[]
  name: string
  layout: 'row' | 'column' | 'grid'
  gapChunks: number
  borderChunks: number
  mode: 'full' | 'terrain_only'
  coastBlend: boolean
  archipelago: boolean
  diplomacy: 'keep' | 'continent_war' | 'peace'
  seed: number
}

export interface StitchPreview {
  success: boolean
  message?: string
  /** PNG data: URL of the stitched map (with kingdoms and towns) */
  image?: string
  widthChunks?: number
  heightChunks?: number
  stats?: MapStatsSummary
  problems?: string[]
}

export interface PickedFile {
  token: string
  name: string
}

export const BLANK_FILLS = ['deep_ocean', 'shallow_waters', 'soil_low:grass_low', 'sand'] as const

/** Max chunks per side for a new world (CoreScale's Leviathan is 24x24) */
export const MAX_BLANK_CHUNKS = 24
