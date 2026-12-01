import { readFileSync } from 'fs'
import path from 'path'
import { afterEach, describe, expect, it } from 'vitest'
import {
  keyCodeName, parseConfigClass, parseConfigJson, readConfigSchemas, readModConfig, serializeConfigJson, validateConfig, writeModConfig, type ConfigSchema,
} from './configs'
import { cleanupTemp, REPO_ROOT, tempDir, write } from './testUtil'

afterEach(cleanupTemp)

const modDir = (folder: string) => path.join(REPO_ROOT, folder === 'ModernAge' ? 'expansions' : 'mods', folder)

describe('config schemas from the suite source', () => {
  it('finds a config file for every suite mod', async () => {
    const expected: Record<string, string> = {
      ApexFactions: 'apexfactions_config.json', CoopHost: 'coophost_config.json', CoreScale: 'corescale_config.json',
      EraChronicle: 'erachronicle_config.json', GrandWarfare: 'grandwarfare_config.json', LinkedContinents: 'linked_continents_config.json', LivingWorld: 'livingworld_config.json',
      SuiteHub: 'suitehub_config.json', VisualPolish: 'visualpolish_config.json', WorldRelics: 'worldrelics_config.json', ModernAge: 'modernage_config.json',
    }
    for (const [folder, file] of Object.entries(expected)) {
      const schemas = await readConfigSchemas(modDir(folder))
      expect(schemas.map(s => s.fileName), folder).toContain(file)
      const s = schemas.find(x => x.fileName === file)!
      expect(s.fields.length, folder).toBeGreaterThan(0)
      expect(s.fields.filter(f => f.type === 'unknown').map(f => f.csType), folder).toEqual([])
    }
  })

  it('reads LivingWorld settings with their ranges and sections', async () => {
    const [s] = await readConfigSchemas(modDir('LivingWorld'))
    const f = (n: string) => s.fields.find(x => x.name === n)!
    expect(s.fileName).toBe('livingworld_config.json')
    expect(f('EnableClimateCycles')).toMatchObject({ type: 'bool', default: true })
    expect(f('EnableLandReclamation')).toMatchObject({ type: 'bool', default: true })
    expect(f('EnableSeaReclamation')).toMatchObject({ type: 'bool', default: true })
    expect(f('EnableArtificialIslands')).toMatchObject({ type: 'bool', default: true })
    expect(f('ClimateIntensity')).toMatchObject({ type: 'float', default: 1, min: 0.25, max: 3 })
    expect(f('MaxClimateTiles')).toMatchObject({ type: 'int', default: 40000, min: 100, max: 500000 })
    expect(f('OverlayToggleKey')).toMatchObject({ type: 'keycode', default: 108 })
    expect(f('ReclaimSpendShare').section).toMatch(/Land Reclamation/)
    expect(f('IceAgeWeight').section).toMatch(/Climate Cycles/)
    expect(s.fields.filter(x => x.type === 'unknown')).toEqual([])
  })

  it('reads CoreScale types and defaults', async () => {
    const [s] = await readConfigSchemas(modDir('CoreScale'))
    const f = (n: string) => s.fields.find(x => x.name === n)!
    expect(f('TurboMode')).toMatchObject({ type: 'bool', default: false })
    expect(f('BattalionPopThreshold')).toMatchObject({ type: 'int', default: 12000 })
    expect(f('ZoomOutMultiplier')).toMatchObject({ type: 'float', default: 2.4 })
    expect(f('OverlayToggleKey')).toMatchObject({ type: 'keycode', default: 289 })
    expect(keyCodeName(289)).toBe('F8')
    expect(f('LodTier1Population').section).toMatch(/Population thresholds/)
    expect(s.fields.some(x => x.name === 'LoadOrCreate')).toBe(false)
  })

  it('shows the long-run stability settings with their ranges', async () => {
    const [s] = await readConfigSchemas(modDir('CoreScale'))
    const f = (n: string) => s.fields.find(x => x.name === n)!
    expect(f('EnableCarryingCapacity')).toMatchObject({ type: 'bool', default: true })
    expect(f('WildDensityPer100Tiles')).toMatchObject({ type: 'float', default: 2, min: 0, max: 50 })
    expect(f('CapacityTaperStart')).toMatchObject({ type: 'float', default: 0.6, min: 0.1, max: 0.95 })
    expect(f('WildCapacityMax')).toMatchObject({ type: 'int', default: 1600, min: 50, max: 100000 })
    expect(f('EnablePerformanceSafety')).toMatchObject({ type: 'bool', default: true })
    expect(f('SafetySlowFrameMs')).toMatchObject({ type: 'float', default: 250, min: 50, max: 2000 })
    expect(f('WildDensityPer100Tiles').section).toMatch(/carrying capacity/i)
    expect(f('WildDensityPer100Tiles').description).toMatch(/home biome/)
    expect(f('FireElementalLandShare')).toMatchObject({ type: 'float', default: 0.08, min: 0, max: 1 })
    expect(f('EnableFireBudget')).toMatchObject({ type: 'bool', default: true })
    expect(f('FireBudgetPer1000Tiles')).toMatchObject({ type: 'float', default: 3, min: 0.1, max: 100 })
    expect(f('FireBudgetMin').section).toMatch(/fire budget/i)
  })

  it('reads enums, ranges and choices from comments', async () => {
    const [vp] = await readConfigSchemas(modDir('VisualPolish'))
    const preset = vp.fields.find(x => x.name === 'Preset')!
    expect(preset.type).toBe('enum')
    expect(preset.enumValues?.find(e => e.name === 'MochaTwilight')?.value).toBe(5)
    expect(preset.default).toBe(0)

    const [apex] = await readConfigSchemas(modDir('ApexFactions'))
    const cluster = apex.fields.find(x => x.name === 'ClusterSizeToFound')!
    expect(cluster).toMatchObject({ min: 4, max: 25, default: 10 })
    expect(apex.fields.find(x => x.name === 'AnimalFoundingPreset')?.choices).toEqual(['AllEligible', 'ApexAndSmart', 'Custom'])
    expect(apex.fields.find(x => x.name === 'SpeciesAllowed')?.type).toBe('map')

    // Living Kingdoms settings show up in the editor with their ranges
    expect(apex.fields.find(x => x.name === 'EnableLivingKingdoms')).toMatchObject({ type: 'bool', default: true })
    expect(apex.fields.find(x => x.name === 'CreatureClusterSize')).toMatchObject({ min: 3, max: 25, default: 8 })
    expect(apex.fields.find(x => x.name === 'MaxLivingKingdoms')).toMatchObject({ min: 5, max: 200, default: 40 })
    expect(apex.fields.find(x => x.name === 'MaxAwakenHorde')).toMatchObject({ type: 'int', min: 50, max: 20000, default: 600 })
    expect(apex.fields.find(x => x.name === 'AscendedRealmMaxPopulation')).toMatchObject({ type: 'int', min: 0, max: 5000, default: 600 })
    expect(apex.fields.find(x => x.name === 'AscendedLegendaryChance')).toMatchObject({ type: 'float', min: 0, max: 1, default: 0.1 })
    expect(apex.fields.find(x => x.name === 'CreatureAllowed')?.type).toBe('map')
  })

  it('reads the dragon protector and Hall of Legends settings', async () => {
    const apex = await readConfigSchemas(modDir('ApexFactions'))
    const dragons = apex.find(s => s.fileName === 'apexfactions_dragons_config.json')!
    expect(dragons.fields.find(x => x.name === 'EnableDragonProtectors')).toMatchObject({ type: 'bool', default: true })
    expect(dragons.fields.find(x => x.name === 'BondAfterYears')).toMatchObject({ min: 1, max: 300, default: 5 })
    expect(dragons.fields.find(x => x.name === 'RaidEnemyCities')).toMatchObject({ type: 'bool', default: false })
    const [era] = await readConfigSchemas(modDir('EraChronicle'))
    expect(era.fields.find(x => x.name === 'EnableLegends')).toMatchObject({ type: 'bool', default: true })
    expect(era.fields.find(x => x.name === 'LegendHeroKills')).toMatchObject({ min: 5, max: 500, default: 25 })
    expect(era.fields.find(x => x.name === 'MaxLegends')).toMatchObject({ min: 50, max: 5000, default: 500 })
  })

  it('shows the WorldBox TV camera settings with their ranges', async () => {
    const [vp] = await readConfigSchemas(modDir('VisualPolish'))
    const f = (n: string) => vp.fields.find(x => x.name === n)!
    expect(f('WorldTvKey')).toMatchObject({ type: 'keycode' })
    expect(keyCodeName(f('WorldTvKey').default as number)).toBe('T')
    expect(f('WorldTvCaptions')).toMatchObject({ type: 'bool', default: true })
    expect(f('WorldTvHideHud')).toMatchObject({ type: 'bool', default: false })
    expect(f('WorldTvShotSeconds')).toMatchObject({ type: 'float', default: 16, min: 5, max: 90 })
    expect(f('WorldTvInputPauseSeconds')).toMatchObject({ type: 'float', default: 6, min: 1, max: 60 })
    expect(f('WorldTvScenicZoom')).toMatchObject({ type: 'float', default: 70, min: 20, max: 250 })
    expect(f('WorldTvShotSeconds').section).toMatch(/WorldBox TV/)
  })

  it('handles enums declared in another file and implicit enum values', () => {
    const src = ['class C {', '  public Mode M = Mode.B;', '  public string Name = "a \\"q\\"";', '}'].join('\n')
    const s = parseConfigClass(src, 'C', 'c_config.json', ['enum Mode { A, B = 5, C }'])!
    expect(s.fields[0]).toMatchObject({ type: 'enum', default: 5 })
    expect(s.fields[0].enumValues).toEqual([{ name: 'A', value: 0 }, { name: 'B', value: 5 }, { name: 'C', value: 6 }])
    expect(s.fields[1].default).toBe('a "q"')
  })
})

describe('config JSON', () => {
  const REAL = `{
  "EnableCustomMapSizes": true,
  "BattalionPopThreshold": 8000,
  "ZoomOutMultiplier": 2.4,
  "ZoomInMin": 4.0,
  "OverlayToggleKey": 289
}`

  it('keeps float literals as floats and ints as ints', () => {
    const doc = parseConfigJson(REAL)
    expect([...doc.floatKeys].sort()).toEqual(['ZoomInMin', 'ZoomOutMultiplier'])
    expect(serializeConfigJson(doc.values, doc.floatKeys)).toBe(REAL)
  })

  it('writes edits with schema types and keeps unknown keys and order', async () => {
    const [schema] = await readConfigSchemas(modDir('CoreScale'))
    const dir = tempDir()
    write(path.join(dir, 'corescale_config.json'), `{\n  "FutureSetting": "x",\n${REAL.slice(2)}`)
    const res = await writeModConfig(dir, schema, { ZoomOutMultiplier: 5, BattalionPopThreshold: '9000', TurboMode: true })
    expect(res.ok).toBe(true)
    const text = readFileSync(path.join(dir, 'corescale_config.json'), 'utf8')
    expect(text.startsWith('{\n  "FutureSetting": "x",')).toBe(true)
    expect(text).toContain('"ZoomOutMultiplier": 5.0')
    // a key the mod dropped (ZoomInMin, gone in 1.2) is kept as it was
    expect(text).toContain('"ZoomInMin": 4.0')
    expect(text).toContain('"BattalionPopThreshold": 9000,')
    expect(text).toContain('"TurboMode": true')
    // fields missing from the file get their defaults, written with the right kind
    expect(text).toContain('"ThrottleParticlesAndFlashes": true')
    const back = await readModConfig(dir, schema)
    expect(back.values.ZoomOutMultiplier).toBe(5)
    expect(back.values.FutureSetting).toBe('x')
  })

  it('rejects bad values without writing', async () => {
    const schema: ConfigSchema = {
      className: 'X', fileName: 'x_config.json', fields: [
        { name: 'N', type: 'int', csType: 'int', min: 1, max: 3 },
        { name: 'F', type: 'float', csType: 'float' },
        { name: 'B', type: 'bool', csType: 'bool' },
        { name: 'S', type: 'string', csType: 'string', choices: ['a', 'b'] },
      ],
    }
    const v = validateConfig(schema, { N: 9, F: 'abc', B: 'yes', S: 'c' })
    expect(Object.keys(v.errors).sort()).toEqual(['B', 'F', 'N', 'S'])
    const dir = tempDir()
    const res = await writeModConfig(dir, schema, { N: 0 })
    expect(res.ok).toBe(false)
  })

  it('reports a broken file and falls back to defaults', async () => {
    const [schema] = await readConfigSchemas(modDir('CoreScale'))
    const dir = tempDir()
    write(path.join(dir, 'corescale_config.json'), '{ broken')
    const r = await readModConfig(dir, schema)
    expect(r.parseError).toBeTruthy()
    expect(r.values.BattalionPopThreshold).toBe(12000)
  })
})

describe('serializeConfigJson with odd text values', () => {
  it('keeps a text value that looks like the float marker as text', () => {
    const text = serializeConfigJson({ Speed: 2, Note: '__float:1, "x": 2' }, ['Speed'])
    expect(JSON.parse(text)).toEqual({ Speed: 2, Note: '__float:1, "x": 2' })
    expect(text).toMatch(/"Speed": 2\.0/)
  })
})
