import { describe, expect, it } from 'vitest'
import { readFileSync } from 'fs'
import { join } from 'path'
import { applyEdits, worldModel } from '../../../electron/ipc/slotsCore'
import type { SaveData } from '../../../shared/wbox'
import { applyToModel, atWar, describeEdit, stage } from './draft'
import type { WorldEdit } from '../../../electron/ipc/slotsCore'

const inputs = JSON.parse(readFileSync(join(__dirname, '../../../shared/wbox/__golden__/inputs.json'), 'utf8')) as { worlds: Record<string, SaveData> }
const world = (): SaveData => structuredClone(inputs.worlds.beta)

describe('draft', () => {
  it('shows staged edits the way the real save will look', () => {
    const base = worldModel(world(), 1, 0)
    const edits: WorldEdit[] = [
      { op: 'renameKingdom', id: 1, name: 'First' },
      { op: 'setColor', id: 2, colorId: 5 },
      { op: 'removeKingdom', id: 3, units: 'release' },
      { op: 'endAllWars' },
      { op: 'startWar', attacker: 1, defender: 2 },
      { op: 'renameWorld', name: 'Draft' },
    ]
    const draft = applyToModel(base, edits)
    const real = world()
    applyEdits(real, edits)
    const after = worldModel(real, 1, 0)
    expect(draft.name).toBe(after.name)
    expect(draft.kingdoms.map(k => [k.id, k.name, k.colorId])).toEqual(after.kingdoms.map(k => [k.id, k.name, k.colorId]))
    expect(draft.cities.map(c => c.id).sort()).toEqual(after.cities.filter(c => c.kingdomId !== null).map(c => c.id).sort())
    expect(draft.wars.filter(w => w.active).length).toBe(after.wars.filter(w => w.active).length)
    expect(atWar(draft, 1, 2)).toBe(true)
    // the base isn't touched
    expect(base.kingdoms).toHaveLength(3)
  })
  it('stages without piling up repeats', () => {
    let e: WorldEdit[] = []
    e = stage(e, { op: 'renameKingdom', id: 1, name: 'A' })
    e = stage(e, { op: 'renameKingdom', id: 2, name: 'B' })
    e = stage(e, { op: 'renameKingdom', id: 1, name: 'C' })
    e = stage(e, { op: 'setLaw', law: 'world_law_hunger', enabled: false })
    e = stage(e, { op: 'setLaw', law: 'world_law_hunger', enabled: true })
    e = stage(e, { op: 'endWar', id: 1 })
    e = stage(e, { op: 'endWar', id: 1 })
    expect(e).toEqual([
      { op: 'renameKingdom', id: 2, name: 'B' },
      { op: 'renameKingdom', id: 1, name: 'C' },
      { op: 'setLaw', law: 'world_law_hunger', enabled: true },
      { op: 'endWar', id: 1 },
      { op: 'endWar', id: 1 },
    ])
  })
  it('describes edits in plain words', () => {
    const base = worldModel(world(), 1, 0)
    expect(describeEdit({ op: 'removeKingdom', id: 3, units: 'delete' }, base)).toBe('Remove Beta Realm 3 and its people')
    expect(describeEdit({ op: 'endAllWars' }, base)).toMatch(/world peace/)
  })
})

describe('draft creatures', () => {
  it('shows a staged thinning the way the save will look', () => {
    const w = world()
    w.actors_data = [...(w.actors_data ?? []), ...Array.from({ length: 12 }, (_, i) => ({ id: 8000 + i, asset_id: 'fire_elemental_horse', created_time: i }))]
    const base = worldModel(w, 1, 0)
    const edits = stage(stage([], { op: 'thinCreatures', species: 'fire_elemental_horse', keep: 8 }), { op: 'thinCreatures', species: 'fire_elemental_horse', keep: 3 })
    expect(edits.length).toBe(1)
    const draft = applyToModel(base, edits)
    applyEdits(w, edits)
    const after = worldModel(w, 1, 0)
    expect(draft.units).toBe(after.units)
    expect(draft.creatures.find(c => c.species === 'fire_elemental_horse')).toEqual(after.creatures.find(c => c.species === 'fire_elemental_horse'))
    expect(describeEdit(edits[0], base)).toBe('Thin wild fire elemental horse from 12 to 3')
  })
})
