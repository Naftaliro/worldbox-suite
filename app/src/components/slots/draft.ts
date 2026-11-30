// What the world editor shows while changes are staged: the world as it was opened, with the
// staged edits applied to the editor's own rows. The real edit happens in the save worker when
// the user saves; this only has to look right until then.

import type { WorldEdit, WorldModel } from '../../../electron/ipc/slotsCore'

export function applyToModel(base: WorldModel, edits: WorldEdit[]): WorldModel {
  const m: WorldModel = {
    ...base,
    kingdoms: base.kingdoms.map(k => ({ ...k })),
    cities: base.cities.map(c => ({ ...c })),
    wars: base.wars.map(w => ({ ...w })),
    laws: base.laws.map(l => ({ ...l })),
    creatures: base.creatures.map(c => ({ ...c })),
  }
  let tempWar = -1
  const kName = (id: number) => m.kingdoms.find(k => k.id === id)?.name ?? `#${id}`
  for (const e of edits) {
    switch (e.op) {
      case 'renameWorld': m.name = e.name.trim(); break
      case 'setAge': m.age = e.age; break
      case 'setLaw': { const l = m.laws.find(x => x.id === e.law); if (l) l.enabled = e.enabled; else m.laws.push({ id: e.law, label: e.law, enabled: e.enabled }); break }
      case 'renameKingdom': {
        const k = m.kingdoms.find(x => x.id === e.id)
        if (k) {
          const old = k.name
          k.name = e.name.trim()
          for (const c of m.cities) if (c.kingdomId === e.id) c.kingdom = k.name
          for (const w of m.wars) {
            w.attackers = w.attackers.map(n => (n === old ? k.name : n))
            w.defenders = w.defenders.map(n => (n === old ? k.name : n))
          }
        }
        break
      }
      case 'setMotto': { const k = m.kingdoms.find(x => x.id === e.id); if (k) k.motto = e.motto; break }
      case 'setColor': { const k = m.kingdoms.find(x => x.id === e.id); if (k) k.colorId = e.colorId; break }
      case 'removeKingdom': {
        const k = m.kingdoms.find(x => x.id === e.id)
        if (!k) break
        m.kingdoms = m.kingdoms.filter(x => x.id !== e.id)
        m.cities = m.cities.filter(c => c.kingdomId !== e.id)
        for (const w of m.wars) {
          if (!w.active) continue
          w.attackers = w.attackers.filter(n => n !== k.name)
          w.defenders = w.defenders.filter(n => n !== k.name)
          if (!w.attackers.length || !w.defenders.length) w.active = false
        }
        break
      }
      case 'renameCity': { const c = m.cities.find(x => x.id === e.id); if (c) c.name = e.name.trim(); break }
      case 'endWar': { const w = m.wars.find(x => x.id === e.id); if (w) w.active = false; break }
      case 'endAllWars': for (const w of m.wars) w.active = false; break
      case 'thinCreatures': {
        const c = m.creatures.find(x => x.species === e.species)
        if (c && c.wild > e.keep) {
          const gone = c.wild - e.keep
          c.wild = e.keep
          c.total -= gone
          m.units -= gone
        }
        break
      }
      case 'startWar': {
        if (!m.kingdoms.some(k => k.id === e.attacker) || !m.kingdoms.some(k => k.id === e.defender)) break
        m.wars.unshift({
          id: tempWar--,
          name: e.name?.trim() || `War of ${kName(e.attacker)} and ${kName(e.defender)}`,
          active: true,
          attackers: [kName(e.attacker)],
          defenders: [kName(e.defender)],
          deaths: 0,
          startedBy: kName(e.attacker),
          winner: 0,
        })
        break
      }
    }
  }
  return m
}

/** Are these two kingdoms already at war in the draft? */
export function atWar(m: WorldModel, a: number, b: number): boolean {
  const an = m.kingdoms.find(k => k.id === a)?.name
  const bn = m.kingdoms.find(k => k.id === b)?.name
  if (!an || !bn) return false
  return m.wars.some(w => w.active && ((w.attackers.includes(an) && w.defenders.includes(bn)) || (w.attackers.includes(bn) && w.defenders.includes(an))))
}

/** Plain-words list of what's staged, for the save bar */
export function describeEdit(e: WorldEdit, base: WorldModel): string {
  const k = (id: number) => base.kingdoms.find(x => x.id === id)?.name ?? `kingdom #${id}`
  switch (e.op) {
    case 'renameWorld': return `Rename the world to "${e.name.trim()}"`
    case 'setAge': return `Switch the age to ${base.ages.find(a => a.id === e.age)?.label ?? e.age}`
    case 'setLaw': return `${e.enabled ? 'Turn on' : 'Turn off'} ${base.laws.find(l => l.id === e.law)?.label ?? e.law}`
    case 'renameKingdom': return `Rename ${k(e.id)} to "${e.name.trim()}"`
    case 'setMotto': return `New motto for ${k(e.id)}`
    case 'setColor': return `New color for ${k(e.id)}`
    case 'removeKingdom': return `Remove ${k(e.id)}${e.units === 'delete' ? ' and its people' : ''}`
    case 'renameCity': return `Rename ${base.cities.find(c => c.id === e.id)?.name ?? 'a city'} to "${e.name.trim()}"`
    case 'endWar': return `End ${base.wars.find(w => w.id === e.id)?.name ?? 'a war'}`
    case 'endAllWars': return 'End every war (world peace)'
    case 'startWar': return `${k(e.attacker)} declares war on ${k(e.defender)}`
    case 'thinCreatures': {
      const n = base.creatures.find(c => c.species === e.species)?.wild ?? 0
      return e.keep === 0 ? `Remove all ${n.toLocaleString()} wild ${speciesLabel(e.species)}` : `Thin wild ${speciesLabel(e.species)} from ${n.toLocaleString()} to ${Math.min(n, e.keep).toLocaleString()}`
    }
  }
}

/**
 * Add an edit, replacing an earlier one it makes pointless (renaming the same kingdom twice,
 * flipping a law back and forth), so the list stays short and readable.
 */
export function stage(edits: WorldEdit[], e: WorldEdit): WorldEdit[] {
  const same = (x: WorldEdit): boolean => {
    if (x.op !== e.op) return false
    switch (e.op) {
      case 'renameWorld': case 'setAge': return true
      case 'setLaw': return (x as typeof e).law === e.law
      case 'renameKingdom': case 'setMotto': case 'setColor': case 'renameCity': return (x as typeof e).id === e.id
      case 'thinCreatures': return (x as typeof e).species === e.species
      default: return false
    }
  }
  return [...edits.filter(x => !same(x)), e]
}

/** "fire_elemental_horse" -> "fire elemental horse" */
export function speciesLabel(id: string): string {
  return id.replace(/_/g, ' ')
}
