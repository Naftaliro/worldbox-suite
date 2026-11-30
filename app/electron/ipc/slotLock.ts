// One writer at a time for WorldBox's save slots. The Save Slots page (its utility process) and
// the Map Editor (its worker thread) both write slot folders; every write from either goes
// through here, so two of them can never be writing (or snapshotting) slots at the same time.

let tail: Promise<unknown> = Promise.resolve()

export function withSlotWrite<T>(fn: () => Promise<T>): Promise<T> {
  const run = tail.then(fn, fn)
  // the next writer waits for this one, whether it worked or not
  tail = run.catch(() => undefined)
  return run
}
