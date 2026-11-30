import { describe, it, expect, beforeEach } from 'vitest'
import { useAppStore, NAV_LIMIT } from './useAppStore'

const s = () => useAppStore.getState()

beforeEach(() => {
  useAppStore.setState({ view: 'home', navBack: [], navForward: [], navGuard: null, navHolds: 0, isLoading: false })
})

describe('back/forward history', () => {
  it('records where you were and goes back and forward', () => {
    s().navigate('mods')
    s().navigate('map')
    expect(s().navBack).toEqual(['home', 'mods'])
    s().goBack()
    expect(s().view).toBe('mods')
    s().goBack()
    expect(s().view).toBe('home')
    s().goBack() // nothing left
    expect(s().view).toBe('home')
    s().goForward()
    s().goForward()
    expect(s().view).toBe('map')
    expect(s().navForward).toEqual([])
    expect(s().navBack).toEqual(['home', 'mods'])
  })

  it('going somewhere new drops the forward history', () => {
    s().navigate('mods')
    s().goBack()
    expect(s().navForward).toEqual(['mods'])
    s().navigate('settings')
    expect(s().navForward).toEqual([])
  })

  it('the same page again is not a step', () => {
    s().navigate('home')
    expect(s().navBack).toEqual([])
  })

  it(`keeps the last ${NAV_LIMIT} pages`, () => {
    for (let i = 0; i < NAV_LIMIT + 10; i++) s().navigate(i % 2 ? 'mods' : 'map')
    expect(s().navBack).toHaveLength(NAV_LIMIT)
  })
})

describe('leave guard and holds', () => {
  it("asks a page with unsaved changes first, and only moves if it says go", () => {
    let pending: (() => void) | null = null
    s().setNavGuard(proceed => { pending = proceed })
    s().navigate('mods')
    expect(s().view).toBe('home')
    pending!()
    expect(s().view).toBe('mods')
  })

  it('back/forward are guarded too', () => {
    s().navigate('mods')
    let asked = 0
    s().setNavGuard(() => { asked++ })
    s().goBack()
    expect(asked).toBe(1)
    expect(s().view).toBe('mods')
  })

  it('a hold stops back/forward until it is let go', () => {
    s().navigate('mods')
    const release = s().holdNav()
    s().goBack()
    expect(s().view).toBe('mods')
    release()
    release() // twice is fine
    expect(s().navHolds).toBe(0)
    s().goBack()
    expect(s().view).toBe('home')
  })

  it('nowhere to go while something is loading', () => {
    s().navigate('mods')
    s().setLoading('Saving...')
    s().goBack()
    expect(s().view).toBe('mods')
    s().setLoading(null)
    expect(s().isLoading).toBe(false)
  })
})
