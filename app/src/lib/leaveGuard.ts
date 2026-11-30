import { useEffect, useRef } from 'react'
import { useAppStore } from '../store/useAppStore'

// While a page has unsaved changes, moving away (sidebar, mouse back/forward, alt+left/right)
// asks first instead of throwing the changes away. ask() opens the page's own "leave without
// saving?" dialog. From that dialog, leave() carries on with the move that was held up
// (false if nothing was, e.g. the page's own button opened it) and stay() drops it.
export function useLeaveGuard(dirty: boolean, ask: () => void) {
  const setNavGuard = useAppStore(s => s.setNavGuard)
  const pending = useRef<(() => void) | null>(null)
  const askRef = useRef(ask)
  askRef.current = ask

  useEffect(() => {
    if (!dirty) {
      pending.current = null
      return
    }
    setNavGuard(proceed => {
      pending.current = proceed
      askRef.current()
    })
    return () => setNavGuard(null)
  }, [dirty])

  const leave = () => {
    const go = pending.current
    pending.current = null
    if (!go) return false
    // the guard goes first, or the move would ask again
    setNavGuard(null)
    go()
    return true
  }
  const stay = () => { pending.current = null }
  return { leave, stay }
}

// While held, back/forward do nothing: for something on the page that can't be left behind
export function useNavHold(held: boolean) {
  const holdNav = useAppStore(s => s.holdNav)
  useEffect(() => (held ? holdNav() : undefined), [held])
}
