// The live world for the co-op page: the map pictures (as canvases), the latest state and the
// power list, for the host's own view and for a guest's. Kept outside React so map updates
// several times a second don't re-render the page; the map view redraws from here.
import type { MapPush, CoopWho } from '../../../electron/ipc/coop'
import type { Catalog } from '../../../electron/ipc/coopCore'

export interface CoopWorld {
  layers: (HTMLCanvasElement | null)[]
  state: Record<string, unknown> | null
  catalog: Catalog | null
  version: number
}

const worlds: Record<CoopWho, CoopWorld> = {
  host: { layers: [null, null], state: null, catalog: null, version: 0 },
  guest: { layers: [null, null], state: null, catalog: null, version: 0 },
}
const listeners = new Set<() => void>()
const bump = (who: CoopWho) => { worlds[who].version++; for (const l of listeners) l() }

export const coopWorld = (who: CoopWho) => worlds[who]
export function subscribeCoop(cb: () => void) { listeners.add(cb); return () => { listeners.delete(cb) } }

/** Paint blocks onto the layer's canvas. The game's row 0 is the bottom of the map; a canvas's is the top. */
export function applyMap(m: MapPush) {
  const W = worlds[m.who]
  let c = W.layers[m.layer]
  if (!c || c.width !== m.w || c.height !== m.h) {
    c = document.createElement('canvas')
    c.width = m.w
    c.height = m.h
    W.layers[m.layer] = c
  }
  const ctx = c.getContext('2d')!
  for (const b of m.blocks) {
    const img = ctx.createImageData(b.w, b.h)
    const row = b.w * 4
    for (let y = 0; y < b.h; y++) img.data.set(b.rgba.subarray(y * row, (y + 1) * row), (b.h - 1 - y) * row)
    ctx.putImageData(img, b.x, m.h - b.y - b.h)
  }
  bump(m.who)
}

export function setState(who: CoopWho, state: Record<string, unknown> | null) { worlds[who].state = state; bump(who) }
export function setCatalog(who: CoopWho, catalog: Catalog | null) { worlds[who].catalog = catalog; bump(who) }

export function resetWorld(who: CoopWho) {
  worlds[who] = { layers: [null, null], state: null, catalog: null, version: worlds[who].version + 1 }
  for (const l of listeners) l()
}

/** Load what the main process already has (the page opened after the world arrived). */
export async function loadWorld(who: CoopWho) {
  const w = await window.electronAPI.coop.world(who)
  for (const m of w.maps) applyMap(m)
  worlds[who].state = w.state
  worlds[who].catalog = w.catalog
  bump(who)
}

let wired = false
/** Listen for world updates once, for the life of the window. */
export function wireCoop() {
  if (wired) return
  wired = true
  const api = window.electronAPI.coop
  api.onMap(applyMap)
  api.onState(m => setState(m.who, m.state))
  api.onHello(m => {
    // a new world: its picture arrives next
    worlds[m.who].layers = [null, null]
    setCatalog(m.who, m.catalog)
  })
}
