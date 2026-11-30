import { describe, it, expect } from 'vitest'
import { lockDownSession } from './session'

describe('lockDownSession', () => {
  it('says no to every permission and stops downloads', () => {
    const calls: Record<string, unknown> = {}
    lockDownSession({
      setPermissionRequestHandler: (h: any) => { calls.request = h },
      setPermissionCheckHandler: (h: any) => { calls.check = h },
      setDevicePermissionHandler: (h: any) => { calls.device = h },
      on: ((event: string, h: any) => { calls[event] = h }) as any,
    } as any)
    let answer: boolean | undefined
    ;(calls.request as any)(null, 'media', (ok: boolean) => { answer = ok })
    expect(answer).toBe(false)
    expect((calls.check as any)()).toBe(false)
    expect((calls.device as any)()).toBe(false)
    let prevented = false
    ;(calls['will-download'] as any)({ preventDefault: () => { prevented = true } })
    expect(prevented).toBe(true)
  })
})
