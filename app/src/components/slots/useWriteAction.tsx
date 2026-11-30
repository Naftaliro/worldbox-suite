import { useState } from 'react'
import ConfirmDialog from '../ConfirmDialog'

type Fail = { success: false; message: string; code?: string }
type Result = { success: true } | Fail

/**
 * Runs a slot write. If WorldBox is running the main process answers { code: 'game-running' }:
 * this asks the user, and runs it again with their go-ahead. Everything else comes back as is.
 */
export function useWriteAction() {
  const [ask, setAsk] = useState<{ message: string; go: () => void; cancel: () => void } | null>(null)

  function run<T extends Result>(write: (confirmRunning: boolean) => Promise<T | Fail>): Promise<T | Fail> {
    return write(false).then(res => {
      if (res.success || (res as Fail).code !== 'game-running') return res
      return new Promise<T | Fail>(resolve => {
        setAsk({
          message: (res as Fail).message,
          go: () => { setAsk(null); write(true).then(resolve, e => resolve({ success: false, message: String(e) })) },
          cancel: () => { setAsk(null); resolve({ success: false, message: '', code: 'canceled' }) },
        })
      })
    })
  }

  const dialog = (
    <ConfirmDialog
      isOpen={!!ask}
      title="WorldBox is running"
      message={ask?.message}
      confirmLabel="Go ahead anyway"
      cancelLabel="Wait"
      onConfirm={() => ask?.go()}
      onCancel={() => ask?.cancel()}
    />
  )
  return { run, dialog }
}
