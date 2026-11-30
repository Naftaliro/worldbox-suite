import { describe, expect, it, beforeEach, afterEach } from 'vitest'
import { mkdtempSync, rmSync, mkdirSync, writeFileSync, existsSync, copyFileSync, readFileSync } from 'fs'
import { tmpdir } from 'os'
import { join } from 'path'
import { worldHistory, frameOf, logText, pickSources, legendsFromSave, openReadOnlyDb } from './historyCore'
import { writeSlot, slotDir, SLOT_FILES, buildMapMeta, type SaveData } from '../../shared/wbox'

const inputs = JSON.parse(readFileSync(join(__dirname, '../../shared/wbox/__golden__/inputs.json'), 'utf8')) as { worlds: Record<string, SaveData> }
const world = (): SaveData => structuredClone(inputs.worlds.beta)

let root: string
let saves: string, autos: string, snaps: string
beforeEach(() => {
  root = mkdtempSync(join(tmpdir(), 'wbhist-'))
  saves = join(root, 'saves'); autos = join(root, 'autosaves'); snaps = join(root, 'snaps')
  mkdirSync(saves, { recursive: true }); mkdirSync(autos, { recursive: true })
})
afterEach(() => rmSync(root, { recursive: true, force: true }))

function at(d: SaveData, t: number, year: number): SaveData {
  d.mapStats = { ...(d.mapStats ?? {}), world_time: t, history_current_year: year, name: 'Old World' }
  return d
}

describe('frames', () => {
  it('maps city zones to their kingdom', () => {
    const d = world()
    const f = frameOf(d, 'This slot')
    expect(f.kingdoms.length).toBe(d.kingdoms!.length)
    const owned = [...f.zones].filter(z => z >= 0).length
    // distinct zones (a fixture city can list a zone twice)
    const zones = new Set<string>()
    for (const c of d.cities!) if ((d.kingdoms ?? []).some(k => k.id === c.kingdomID)) for (const z of c.zones ?? []) zones.add(`${z.x ?? 0},${z.y ?? 0}`)
    expect(owned).toBe(zones.size)
  })

  it('collects the slot, its snapshots and matching autosaves, oldest first', () => {
    writeSlot(saves, 4, at(world(), 600, 10), { snapshotsRoot: snaps })
    // a second save: the first becomes a snapshot
    writeSlot(saves, 4, at(world(), 1800, 30), { snapshotsRoot: snaps })
    // an autosave of the same world, and one of another world
    const a1 = join(autos, '1001'); mkdirSync(a1)
    const mid = at(world(), 1200, 20)
    writeFileSync(join(a1, 'map.wbax'), JSON.stringify(mid))
    writeFileSync(join(a1, 'map.meta'), JSON.stringify(buildMapMeta(mid)))
    const a2 = join(autos, '1002'); mkdirSync(a2)
    const other = at(world(), 900, 15); other.mapStats!.name = 'Somewhere Else'
    writeFileSync(join(a2, 'map.wbax'), JSON.stringify(other))
    writeFileSync(join(a2, 'map.meta'), JSON.stringify(buildMapMeta(other)))
    const h = worldHistory(saves, autos, snaps, 4)
    expect(h.frames.map(f => f.year)).toEqual([10, 20, 30])
    expect(h.frames[h.frames.length - 1].source).toBe('This slot')
    expect(h.worldName).toBe('Old World')
    expect(h.base.startsWith('data:image/png;base64,')).toBe(true)
    expect(h.notes.some(n => /history database/.test(n))).toBe(true)
  })

  it('spreads a long history over the frame budget and keeps the newest', () => {
    const cur = { file: 'c', source: 'This slot', worldTime: 10000, size: 1 }
    const others = Array.from({ length: 100 }, (_, i) => ({ file: `f${i}`, source: 'Autosave', worldTime: (i + 1) * 90, size: 1 }))
    const p = pickSources(cur, others, 10)
    expect(p.length).toBeLessThanOrEqual(10)
    expect(p[p.length - 1]).toBe(cur)
    expect(p[0].worldTime).toBe(90)
  })
})

describe('legends', () => {
  it('ranks rulers by reign and wars by deaths', () => {
    const d = at(world(), 6000, 100)
    d.kingdoms![0].past_rulers = [{ id: 1, name: 'Long', timestamp_ago: 60, timestamp_end: 3060 }, { id: 2, name: 'Now', timestamp_ago: 3060 }]
    d.wars = [
      { id: 1, name: 'Small War', created_time: 100, died_time: 200, total_deaths: 3, winner: 3, main_attacker: d.kingdoms![0].id, main_defender: d.kingdoms![1].id },
      { id: 2, name: 'Great War', created_time: 300, total_deaths: 90, main_attacker: d.kingdoms![1].id, main_defender: 999 },
    ]
    d.mapStats!.id_war = 3
    const l = legendsFromSave(d, new Map([[999, 'Fallen Realm']]))
    expect(l.rulers[0].name).toBe('Long')
    expect(l.rulers[0].years).toBe(50)
    expect(l.rulers.find(r => r.name === 'Now')!.to).toBeNull()
    expect(l.wars[0].name).toBe('Great War')
    expect(l.wars[0].defender).toBe('Fallen Realm')
    expect(l.wars[0].outcome).toBe('still going')
    expect(l.wars[1].outcome).toBe('ended in peace')
  })

  it('words the world log', () => {
    expect(logText('king_killed', 'Windsia', 'Pinova', 'Clelfild')).toBe('Pinova, ruler of Windsia, was killed by Clelfild')
    expect(logText('diplomacy_war_started', 'A', 'B', '')).toBe('A declared war on B')
    expect(logText('disaster_meteorite', '', '', '')).toBe('Disaster: meteorite')
  })
})

type SqlMod = { DatabaseSync: new (p: string) => { exec(s: string): void; close(): void } }
const hasSqlite = !!openReadOnlyDb(':memory:')

describe.skipIf(!hasSqlite)('history database', () => {
  it('reads fallen kingdoms, the log and population from map_stats.s3db', () => {
    writeSlot(saves, 2, at(world(), 1200, 20), { snapshotsRoot: snaps })
    const mod = (process as unknown as { getBuiltinModule: (id: string) => SqlMod }).getBuiltinModule('node:sqlite')
    const db = new mod.DatabaseSync(join(slotDir(saves, 2), SLOT_FILES.stats))
    db.exec(`CREATE TABLE KingdomData (id INT, name VARCHAR, color_id INT, created_time DOUBLE, died_time DOUBLE, total_kills INT, total_deaths INT, total_births INT, renown INT);
      INSERT INTO KingdomData VALUES (77, 'Lost Empire', 5, 60, 900, 40, 20, 30, 500);
      CREATE TABLE WorldLogMessage (asset_id VARCHAR, timestamp INT, special1 VARCHAR, special2 VARCHAR, special3 VARCHAR, color_special_1 VARCHAR);
      INSERT INTO WorldLogMessage VALUES ('kingdom_new', 60, 'Lost Empire', NULL, NULL, '#8AA3FF'), ('kingdom_destroyed', 900, 'Lost Empire', NULL, NULL, NULL), ('king_new', 70, 'Lost Empire', 'Bob', NULL, NULL);
      CREATE TABLE KingdomYearly10 (id INT, timestamp INT, population INT);
      INSERT INTO KingdomYearly10 VALUES (77, 0, 10), (77, 10, 40);
      CREATE TABLE WorldYearly10 (timestamp INT, population_civ INT, population_beasts INT);
      INSERT INTO WorldYearly10 VALUES (0, 50, 5), (10, 90, 10);`)
    db.close()
    const h = worldHistory(saves, autos, snaps, 2)
    expect(h.legends.historyDb).toBe(true)
    expect(h.legends.fallen[0]).toMatchObject({ name: 'Lost Empire', founded: 1, fell: 15, years: 14 })
    expect(h.legends.timeline.map(e => e.text)).toEqual(['Lost Empire was founded', 'Bob became ruler of Lost Empire', 'Lost Empire fell'])
    expect(h.legends.population?.years).toEqual([0, 10])
    expect(h.legends.population?.world).toEqual([55, 100])
    expect(h.legends.population?.kingdoms[0]).toMatchObject({ id: 77, name: 'Lost Empire', colorId: 5, values: [10, 40] })
  })
})

const REAL = 'C:/Users/root/dev/wb-testdata/saves-copy'
describe.skipIf(!existsSync(join(REAL, 'save12', 'map_stats.s3db')) || !hasSqlite)('a real save copy', () => {
  it('builds history and legends', () => {
    const sv = join(root, 'real')
    mkdirSync(join(sv, 'save12'), { recursive: true })
    for (const f of ['map.wbox', 'map.meta', 'preview.png', 'map_stats.s3db']) copyFileSync(join(REAL, 'save12', f), join(sv, 'save12', f))
    const h = worldHistory(sv, autos, snaps, 12)
    expect(h.frames.length).toBe(1)
    expect(h.legends.fallen.length).toBeGreaterThan(0)
    expect(h.legends.timeline.length).toBeGreaterThan(20)
    expect(h.legends.rulers.length).toBeGreaterThan(0)
    expect(h.legends.population!.years.length).toBeGreaterThan(10)
  })
})
