// Worker thread for the Map Editor. Opening, saving and stitching a giant world means parsing and
// writing hundreds of MB of JSON; done here, the main process (window, title bar, other pages'
// calls) never waits on it.

import { parentPort, workerData } from 'worker_threads'
import { MapEditorSession, buildCatalog, type CorePaths } from './mapEditorCore'
import { workerCall, transferablesOf, type WorkerRequest, type WorkerReply } from './mapEditorProtocol'

const session = new MapEditorSession(workerData as CorePaths)

parentPort?.on('message', (msg: WorkerRequest) => {
  let reply: WorkerReply
  try {
    const value = workerCall(session, buildCatalog, msg.method, msg.args)
    reply = { id: msg.id, ok: true, value }
  } catch (err) {
    reply = { id: msg.id, ok: false, error: (err as Error)?.message ?? String(err) }
  }
  parentPort?.postMessage(reply, reply.ok ? transferablesOf(reply.value) : [])
})
