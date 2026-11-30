// What the main process asks the Map Editor worker, and how. The same dispatch runs in-process
// when a worker can't be started, so both paths behave the same. No Electron here.

import type { MapEditorSession, CoreSource, CoreTarget, CoreSaveRequest, Catalog, CorePaths } from './mapEditorCore'
import type { StitchRequest } from './mapEditorTypes'

export type WorkerMethod = 'setPaths' | 'catalog' | 'choices' | 'open' | 'close' | 'save' | 'stitch' | 'openStitched' | 'saveStitched'

export interface WorkerRequest {
  id: number
  method: WorkerMethod
  args: unknown[]
}

export type WorkerReply = { id: number; ok: true; value: unknown } | { id: number; ok: false; error: string }

export function workerCall(session: MapEditorSession, catalog: () => Catalog, method: WorkerMethod, args: unknown[]): unknown {
  switch (method) {
    case 'setPaths': session.setPaths(args[0] as CorePaths); return null
    case 'catalog': return catalog()
    case 'choices': return session.choices()
    case 'open': return session.open(args[0] as CoreSource)
    case 'close': session.close(); return null
    case 'save': return session.save(args[0] as CoreSaveRequest)
    case 'stitch': return session.stitch(args[0] as StitchRequest, args[1] as CoreSource[])
    case 'openStitched': return session.openStitched()
    case 'saveStitched': return session.saveStitched(args[0] as CoreTarget)
    default: throw new Error(`Unknown map editor call: ${String(method)}`)
  }
}

/** Big typed arrays in a reply are moved, not copied, back to the main process */
export function transferablesOf(value: unknown): ArrayBuffer[] {
  const out: ArrayBuffer[] = []
  const seen = new Set<ArrayBuffer>()
  const visit = (v: unknown, depth: number) => {
    if (!v || typeof v !== 'object' || depth > 3) return
    if (ArrayBuffer.isView(v)) {
      const buf = v.buffer
      // only buffers the view owns outright; a shared one would be pulled from under its owner
      if (buf instanceof ArrayBuffer && v.byteOffset === 0 && v.byteLength === buf.byteLength && !seen.has(buf) && v.byteLength > 4096) {
        seen.add(buf)
        out.push(buf)
      }
      return
    }
    if (Array.isArray(v)) return
    for (const k of Object.keys(v)) visit((v as Record<string, unknown>)[k], depth + 1)
  }
  visit(value, 0)
  return out
}
