import { describe, it, expect, beforeEach, afterEach } from 'vitest'
import { mkdtempSync, rmSync, mkdirSync, existsSync, readdirSync, writeFileSync, copyFileSync, statSync, utimesSync } from 'fs'
import { tmpdir } from 'os'
import { join } from 'path'
import {
  MapEditorSession,
  buildCatalog,
  gridFromPage,
  repaintedCells,
  newProblems,
  isTownBuilding,
  listAutosaves,
  type CorePaths,
} from './mapEditorCore'
import { resolveMaterial } from './mapMaterial'
import { transferablesOf } from './mapEditorProtocol'
import { checkSource } from './mapEditor'
import { TileGrid, decodeTiles, readWboxFile, verifySave, writeSlot, generateTemplateWorld, readMeta, SLOT_FILES, listSnapshots } from '../../shared/wbox'
import type { StitchRequest } from './mapEditorTypes'

let root: string
let paths: CorePaths

beforeEach(() => {
  root = mkdtempSync(join(tmpdir(), 'wbmap-'))
  paths = { savesDir: join(root, 'saves'), autosavesDir: join(root, 'autosaves'), snapshotsRoot: join(root, 'snapshots') }
  mkdirSync(paths.savesDir, { recursive: true })
})
afterEach(() => rmSync(root, { recursive: true, force: true }))

function seedSlot(slot: number, template = 'template:continents') {
  writeSlot(paths.savesDir, slot, generateTemplateWorld(template), { snapshotsRoot: paths.snapshotsRoot })
}

const STITCH: Omit<StitchRequest, 'sources'> = {
  name: 'Twin', layout: 'row', gapChunks: 1, borderChunks: 0, mode: 'full', coastBlend: true, archipelago: false, diplomacy: 'keep', seed: 7,
}

describe('catalog', () => {
  it('has a colour for every tile a material can make', () => {
    const { entries, colors } = buildCatalog()
    const ground = ['deep_ocean', 'sand', 'soil_low', 'soil_high', 'hills', 'mountains', 'soil_high:grass_high']
    for (const e of entries) {
      for (const g of ground) {
        const t = resolveMaterial(e.material, g)
        if (t) expect(colors[t], `${e.id} on ${g} -> ${t}`).toBeTypeOf('number')
      }
    }
    expect(entries.some(e => e.group === 'Biomes' && e.id === 'biome:grass')).toBe(true)
  })

  it('tells town buildings from trees and plants', () => {
    for (const a of ['house_human', 'hall_orc', 'fishing_docks_dwarf', 'windmill_human', 'stockpile', 'bonfire', 'mine', 'watch_tower_human', 'tent_human', 'well']) expect(isTownBuilding(a), a).toBe(true)
    for (const a of ['desert_plant', 'jungle_tree', 'tree_green', 'flower', 'fruit_bush', 'wheat', 'mineral_stone', 'mushroom_red', 'cacti_tree', 'palm_tree', 'poop', 'green_herb']) expect(isTownBuilding(a), a).toBe(false)
  })
})

describe('opening', () => {
  it('lists slots with thumbnails, templates, and opens a slot as a paintable document', () => {
    seedSlot(2)
    const s = new MapEditorSession(paths)
    const ch = s.choices()
    expect(ch.slots).toHaveLength(30)
    expect(ch.slots[1].occupied).toBe(true)
    expect(ch.slots[1].thumb.startsWith('data:image/png;base64,')).toBe(true)
    expect(ch.templates.length).toBe(4)
    const doc = s.open({ kind: 'slot', slot: 2 })
    expect(doc.width).toBe(256)
    expect(doc.cells.length).toBe(256 * 256)
    expect(doc.colors.length).toBe(doc.palette.length)
    expect(doc.source).toEqual({ kind: 'slot', slot: 2, label: 'Slot 2' })
  })

  it('makes blank worlds and refuses silly sizes', () => {
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'blank', widthChunks: 3, heightChunks: 2, fill: 'deep_ocean' })
    expect([doc.width, doc.height]).toEqual([192, 128])
    expect(() => s.open({ kind: 'blank', widthChunks: 25, heightChunks: 2, fill: 'deep_ocean' })).toThrow()
    expect(() => s.open({ kind: 'blank', widthChunks: 2, heightChunks: 2, fill: 'lava0' })).toThrow()
  })

  it('reads autosaves (plain JSON .wbax), newest first', () => {
    const data = generateTemplateWorld('template:pangaea')
    for (const [id, age] of [['100', 2000], ['200', 1000]] as const) {
      const dir = join(paths.autosavesDir, id)
      mkdirSync(dir, { recursive: true })
      writeFileSync(join(dir, 'map.wbax'), JSON.stringify(data))
      writeFileSync(join(dir, SLOT_FILES.meta), JSON.stringify({ width: 4, height: 4, mapStats: { name: `auto ${id}` } }))
      utimesSync(join(dir, 'map.wbax'), new Date(Date.now() - age * 1000), new Date(Date.now() - age * 1000))
    }
    const list = listAutosaves(paths.autosavesDir)
    expect(list.map(a => a.id)).toEqual(['200', '100'])
    expect(list[0].name).toBe('auto 200')
    const s = new MapEditorSession(paths)
    expect(s.open({ kind: 'autosave', id: '100' }).width).toBe(256)
    expect(() => s.open({ kind: 'autosave', id: '../saves' })).toThrow()
  })
})

describe('page input checks', () => {
  it('only accepts real slots and picked files', () => {
    expect(checkSource({ kind: 'slot', slot: 3 })).toEqual({ kind: 'slot', slot: 3 })
    expect(() => checkSource({ kind: 'slot', slot: 0 })).toThrow()
    expect(() => checkSource({ kind: 'slot', slot: 2.5 })).toThrow()
    expect(() => checkSource({ kind: 'file', token: 'nope' })).toThrow()
    expect(() => checkSource({ kind: 'file', path: 'C:/Windows/win.ini' })).toThrow()
    expect(() => checkSource({ kind: 'autosave', id: '..\\x' })).toThrow()
  })

  it('checks the edited grid', () => {
    expect(() => gridFromPage(2, 2, ['sand'], new Uint16Array(3))).toThrow()
    expect(() => gridFromPage(2, 2, ['sand'], Uint16Array.from([0, 0, 0, 1]))).toThrow()
    expect(() => gridFromPage(2, 2, ['../../etc'], new Uint16Array(4))).toThrow()
    expect(() => gridFromPage(2, 2, ['sand'], [0, 0, 0, 0])).toThrow()
    expect(gridFromPage(2, 2, ['sand', 'soil_low:grass_low'], Uint16Array.from([0, 1, 1, 0])).get(1, 0)).toBe('soil_low:grass_low')
  })

  it('finds repainted cells by name, even with a reordered palette', () => {
    const a = TileGrid.fromRows([['sand', 'deep_ocean']])
    const b = new TileGrid(2, 1, ['deep_ocean', 'sand', 'lava0'], Uint16Array.from([1, 2]))
    expect([...repaintedCells(a, b).indices]).toEqual([1])
    expect(newProblems(['old'], ['old', 'new'])).toEqual(['new'])
  })
})

describe('saving', () => {
  it('saves paint back to its slot: snapshot first, history database kept, round-trips clean', () => {
    seedSlot(1)
    writeFileSync(join(paths.savesDir, 'save1', SLOT_FILES.stats), 'sqlite')
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 1 })
    const palette = [...doc.palette, 'lava2']
    const cells = doc.cells.slice()
    for (let i = 0; i < 500; i++) cells[i] = palette.length - 1
    const res = s.save({ docId: doc.docId, target: { kind: 'slot', slot: 1 }, name: 'Lava Coast', palette, cells })
    expect(res.success).toBe(true)
    expect(res.removedStats).toBe(false)
    expect(res.snapshot && existsSync(res.snapshot)).toBe(true)
    expect(existsSync(join(paths.savesDir, 'save1', SLOT_FILES.stats))).toBe(true)
    const back = readWboxFile(join(paths.savesDir, 'save1', SLOT_FILES.map))
    expect(verifySave(back)).toEqual([])
    expect(back.mapStats?.name).toBe('Lava Coast')
    expect(readMeta(join(paths.savesDir, 'save1', SLOT_FILES.meta)).mapStats?.name).toBe('Lava Coast')
    const g = decodeTiles(back)
    expect(g.getIndex(0)).toBe('lava2')
    expect(g.getIndex(499)).toBe('lava2')
    expect(g.getIndex(500)).toBe(doc.palette[doc.cells[500]])
    // the unused palette entries were dropped
    expect(back.tileMap).not.toContain(undefined)
  })

  it('a world moved to another slot drops that slot\'s old history database, and later saves there keep it', () => {
    seedSlot(1)
    seedSlot(4, 'template:archipelago')
    writeFileSync(join(paths.savesDir, 'save4', SLOT_FILES.stats), 'other world')
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 1 })
    const res = s.save({ docId: doc.docId, target: { kind: 'slot', slot: 4 }, name: '', palette: doc.palette, cells: doc.cells })
    expect(res.success && res.removedStats).toBe(true)
    expect(res.source).toEqual({ kind: 'slot', slot: 4, label: 'Slot 4' })
    expect(listSnapshots(paths.snapshotsRoot, 4).length).toBeGreaterThan(0)
    writeFileSync(join(paths.savesDir, 'save4', SLOT_FILES.stats), 'new history')
    const res2 = s.save({ docId: doc.docId, target: { kind: 'slot', slot: 4 }, name: '', palette: doc.palette, cells: doc.cells })
    expect(res2.removedStats).toBe(false)
  })

  it('refuses to write back over a slot that was saved by something else since it was opened', () => {
    seedSlot(2)
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 2 })
    const file = join(paths.savesDir, 'save2', SLOT_FILES.map)
    const later = new Date(statSync(file).mtimeMs + 5000)
    utimesSync(file, later, later)
    const res = s.save({ docId: doc.docId, target: { kind: 'slot', slot: 2 }, name: '', palette: doc.palette, cells: doc.cells })
    expect(res.success).toBe(false)
    expect(res.code).toBe('changed')
    // another slot is fine, and after reopening the same slot is too
    expect(s.save({ docId: doc.docId, target: { kind: 'slot', slot: 5 }, name: '', palette: doc.palette, cells: doc.cells }).success).toBe(true)
    const again = s.open({ kind: 'slot', slot: 2 })
    expect(s.save({ docId: again.docId, target: { kind: 'slot', slot: 2 }, name: '', palette: again.palette, cells: again.cells }).success).toBe(true)
  })

  it('fixes fire and frost on repainted tiles', () => {
    const data = generateTemplateWorld('template:continents')
    const w = data.width * 64
    data.fire = [0, 1, 2]
    data.frozen_tiles = [5, 6]
    writeSlot(paths.savesDir, 3, data, { snapshotsRoot: paths.snapshotsRoot })
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 3 })
    const palette = [...doc.palette, 'soil_low']
    const cells = doc.cells.slice()
    cells[1] = palette.length - 1
    cells[5] = palette.length - 1
    expect(s.save({ docId: doc.docId, target: { kind: 'slot', slot: 3 }, name: '', palette, cells }).success).toBe(true)
    const back = readWboxFile(join(paths.savesDir, 'save3', SLOT_FILES.map))
    expect(back.fire).not.toContain(1)
    expect(back.frozen_tiles).not.toContain(5)
    expect(back.frozen_tiles).toContain(6)
    expect(w).toBe(256)
  })

  it('saves to a .wbox file and refuses a closed document', () => {
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'template', id: 'template:ring_atoll' })
    const file = join(root, 'out', 'atoll.wbox')
    expect(s.save({ docId: doc.docId, target: { kind: 'file', path: file }, name: 'Atoll', palette: doc.palette, cells: doc.cells }).success).toBe(true)
    expect(readWboxFile(file).mapStats?.name).toBe('Atoll')
    s.close()
    expect(s.save({ docId: doc.docId, target: { kind: 'file', path: file }, name: '', palette: doc.palette, cells: doc.cells }).success).toBe(false)
  })

  it('a refused save leaves the open world untouched', () => {
    seedSlot(1)
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 1 })
    expect(() => s.save({ docId: doc.docId, target: { kind: 'slot', slot: 1 }, name: '', palette: ['BAD NAME'], cells: doc.cells })).toThrow()
    const ok = s.save({ docId: doc.docId, target: { kind: 'slot', slot: 1 }, name: '', palette: doc.palette, cells: doc.cells })
    expect(ok.success).toBe(true)
  })
})

describe('stitching', () => {
  it('stitches slots and templates, previews, opens and writes the result', () => {
    seedSlot(1)
    const s = new MapEditorSession(paths)
    const prev = s.stitch({ ...STITCH, sources: [] }, [{ kind: 'slot', slot: 1 }, { kind: 'template', id: 'template:pangaea' }])
    expect(prev.success).toBe(true)
    expect(prev.problems).toEqual([])
    expect(prev.widthChunks).toBe(4 + 1 + 4)
    expect(prev.image?.startsWith('data:image/png;base64,')).toBe(true)
    const doc = s.openStitched()
    expect(doc.width).toBe(9 * 64)
    expect(doc.source.kind).toBe('stitched')
    const res = s.saveStitched({ kind: 'slot', slot: 7 })
    expect(res.success).toBe(true)
    expect(verifySave(readWboxFile(join(paths.savesDir, 'save7', SLOT_FILES.map)))).toEqual([])
    // the stitched document saved to a different slot gets that slot's stats dropped
    writeFileSync(join(paths.savesDir, 'save7', SLOT_FILES.stats), 'x')
    const r2 = s.save({ docId: doc.docId, target: { kind: 'slot', slot: 7 }, name: '', palette: doc.palette, cells: doc.cells })
    expect(r2.removedStats).toBe(true)
  })

  it('needs 2 to 9 worlds', () => {
    const s = new MapEditorSession(paths)
    expect(s.stitch({ ...STITCH, sources: [] }, [{ kind: 'template', id: 'template:pangaea' }]).success).toBe(false)
    expect(() => s.openStitched()).toThrow()
  })
})

describe('slot write lock', () => {
  it('runs slot writes one at a time, even when one fails', async () => {
    const { withSlotWrite } = await import('./slotLock')
    const log: string[] = []
    const job = (name: string, ms: number, fail = false) => withSlotWrite(async () => {
      log.push(`${name} start`)
      await new Promise(r => setTimeout(r, ms))
      log.push(`${name} end`)
      if (fail) throw new Error(name)
      return name
    })
    const results = await Promise.allSettled([job('a', 30, true), job('b', 5), job('c', 1)])
    expect(log).toEqual(['a start', 'a end', 'b start', 'b end', 'c start', 'c end'])
    expect(results.map(r => r.status)).toEqual(['rejected', 'fulfilled', 'fulfilled'])
  })
})

describe('worker transfer', () => {
  it('moves the big typed arrays of a document', () => {
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'template', id: 'template:continents' })
    const bufs = transferablesOf(doc)
    expect(bufs).toContain(doc.cells.buffer)
  })
})

// The 12 real saves copied for testing (not in the repo): open, repaint, save to a test slot, reopen
const REAL = 'C:/Users/root/dev/wb-testdata/saves-copy'
describe.skipIf(!existsSync(REAL))('real save copies', () => {
  it('every copied slot opens, saves back unchanged-but-for-paint and stays clean', () => {
    const slots = readdirSync(REAL).filter(d => /^save\d+$/.test(d) && existsSync(join(REAL, d, 'map.wbox')))
    for (const d of slots) {
      const dir = join(paths.savesDir, d)
      mkdirSync(dir, { recursive: true })
      for (const f of readdirSync(join(REAL, d))) if (statSync(join(REAL, d, f)).isFile()) copyFileSync(join(REAL, d, f), join(dir, f))
    }
    const s = new MapEditorSession(paths)
    for (const d of slots) {
      const slot = Number(d.slice(4))
      const doc = s.open({ kind: 'slot', slot })
      const palette = [...doc.palette, 'soil_low:grass_low']
      const cells = doc.cells.slice()
      for (let i = 0; i < Math.min(2000, cells.length); i++) cells[i] = palette.length - 1
      const before = verifySave(readWboxFile(join(dir(d), SLOT_FILES.map)))
      const res = s.save({ docId: doc.docId, target: { kind: 'slot', slot }, name: '', palette, cells })
      expect(res.success, `${d}: ${res.message} ${res.problems?.join('; ')}`).toBe(true)
      const after = verifySave(readWboxFile(join(dir(d), SLOT_FILES.map)))
      expect(newProblems(before, after), d).toEqual([])
      expect(decodeTiles(readWboxFile(join(dir(d), SLOT_FILES.map))).getIndex(0)).toBe('soil_low:grass_low')
    }
    function dir(d: string) { return join(paths.savesDir, d) }
  }, 120000)
})

describe('life tools and picture worlds', () => {
  it('lists the world\'s species first, then the game\'s others', () => {
    seedSlot(1)
    const doc = new MapEditorSession(paths).open({ kind: 'slot', slot: 1 })
    expect(doc.species.length).toBeGreaterThan(10)
    expect(doc.species.some(s => s.id === 'human')).toBe(true)
    const firstNew = doc.species.findIndex(s => s.units === 0)
    if (firstNew > 0) expect(doc.species.slice(firstNew).every(s => s.units === 0)).toBe(true)
  })

  it('saves placed kingdoms, units and lairs with the paint, and hands back the updated world', () => {
    seedSlot(1)
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 1 })
    // a land tile no city owns
    const land = (i: number) => /^(sand|soil_|hills)/.test(doc.palette[doc.cells[i]])
    let spot = -1
    for (let i = doc.width * 70 + 70; i < doc.cells.length; i += 37) if (land(i)) { spot = i; break }
    expect(spot).toBeGreaterThan(0)
    const x = spot % doc.width
    const y = Math.floor(spot / doc.width)
    const res = s.save({
      docId: doc.docId, target: { kind: 'slot', slot: 1 }, name: '', palette: doc.palette, cells: doc.cells,
      life: [
        { kind: 'kingdom', x, y, species: 'human', name: 'Newhold', radiusZones: 1, settlers: 6, seed: 4 },
        { kind: 'lair', x, y, species: 'wolf', count: 6, name: '', seed: 5 },
      ],
    })
    expect(res.success, res.message).toBe(true)
    expect(res.life?.kingdoms).toBe(1)
    expect(res.life?.added).toBe(12)
    expect(res.doc?.stats.kingdoms).toBe(doc.stats.kingdoms + 1)
    const back = readWboxFile(join(paths.savesDir, 'save1', SLOT_FILES.map))
    expect(verifySave(back)).toEqual([])
    expect(back.kingdoms?.some(k => k.name === 'Newhold')).toBe(true)
  })

  it('rejects malformed life edits without touching the slot', () => {
    seedSlot(1)
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'slot', slot: 1 })
    const before = statSync(join(paths.savesDir, 'save1', SLOT_FILES.map)).mtimeMs
    expect(() => s.save({ docId: doc.docId, target: { kind: 'slot', slot: 1 }, name: '', palette: doc.palette, cells: doc.cells, life: [{ kind: 'units', x: -5, y: 0, species: 'rat', radius: 1, count: 1, seed: 1 }] })).toThrow()
    expect(statSync(join(paths.savesDir, 'save1', SLOT_FILES.map)).mtimeMs).toBe(before)
  })

  it('opens a world built from a picture, and checks its size', () => {
    const palette = ['deep_ocean', 'soil_low:grass_low']
    const cells = new Uint16Array(64 * 128)
    for (let i = 0; i < cells.length; i += 3) cells[i] = 1
    const s = new MapEditorSession(paths)
    const doc = s.open({ kind: 'cells', name: 'From Paint', width: 64, height: 128, palette, cells })
    expect(doc.name).toBe('From Paint')
    expect(doc.height).toBe(128)
    expect(doc.source.kind).toBe('cells')
    expect(() => s.open({ kind: 'cells', name: 'x', width: 70, height: 64, palette, cells: new Uint16Array(70 * 64) })).toThrow()
    expect(checkSource({ kind: 'cells', name: 'x', width: 64, height: 64, palette, cells: new Uint16Array(4096) }).kind).toBe('cells')
    expect(() => checkSource({ kind: 'cells', name: 'x', width: 64, height: 64, palette, cells: [0] })).toThrow()
  })
})
