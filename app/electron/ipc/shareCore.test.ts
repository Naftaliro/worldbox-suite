import { describe, expect, it, beforeEach, afterEach } from 'vitest'
import { mkdtempSync, rmSync, mkdirSync, writeFileSync, readFileSync } from 'fs'
import { tmpdir } from 'os'
import { join } from 'path'
import { deflateRawSync, deflateSync } from 'zlib'
import { buildShare, openShare, modDiff, cleanInfo } from './shareCore'
import { readZip, writeZip, crc32 } from './zipLite'
import { writeSlot, generateTemplateWorld, slotDir, SLOT_FILES } from '../../shared/wbox'

let root: string
beforeEach(() => { root = mkdtempSync(join(tmpdir(), 'wbshare-')) })
afterEach(() => rmSync(root, { recursive: true, force: true }))

describe('zipLite', () => {
  it('round-trips entries, stored or deflated', () => {
    const big = Buffer.from('hello world '.repeat(1000))
    const rnd = Buffer.from(Array.from({ length: 300 }, (_, i) => (i * 7919) & 255))
    const z = writeZip([{ name: 'a.txt', data: big }, { name: 'b.bin', data: rnd }])
    const r = readZip(z)
    expect(r.get('a.txt')).toEqual(big)
    expect(r.get('b.bin')).toEqual(rnd)
    expect(crc32(Buffer.from('123456789'))).toBe(0xcbf43926)
  })

  it('refuses paths, too many files, and damaged data', () => {
    expect(() => writeZip([{ name: '../evil', data: Buffer.from('x') }])).toThrow()
    // hand-craft a zip with a path in its name
    const z = writeZip([{ name: 'okname', data: Buffer.from('x') }])
    const evil = Buffer.from(z.toString('latin1').replace(/okname/g, '../..x'), 'latin1')
    expect(() => readZip(evil)).toThrow(/shouldn't/)
    expect(() => readZip(writeZip(Array.from({ length: 5 }, (_, i) => ({ name: `f${i}`, data: Buffer.from('x') }))), { maxEntries: 4 })).toThrow(/too many/)
    const good = writeZip([{ name: 'f', data: Buffer.from('some text that compresses '.repeat(20)) }])
    const bad = Buffer.from(good)
    bad[40] ^= 0xff
    expect(() => readZip(bad)).toThrow()
    expect(() => readZip(Buffer.from('not a zip at all, nope, nothing here'))).toThrow(/not a zip/)
  })

  it('refuses a zip bomb entry', () => {
    const z = writeZip([{ name: 'big', data: Buffer.alloc(2 * 1024 * 1024) }])
    expect(() => readZip(z, { maxEntryBytes: 1024 * 1024 })).toThrow(/too big/)
    void deflateRawSync
  })
})

describe('shareCore', () => {
  function seed(): string {
    const saves = join(root, 'saves')
    mkdirSync(saves, { recursive: true })
    writeSlot(saves, 3, generateTemplateWorld('template:continents'), { snapshotsRoot: join(root, 'snaps') })
    return slotDir(saves, 3)
  }

  it('packs a slot with its mods and reads it back', () => {
    const dir = seed()
    const { zip, info } = buildShare({ slotDir: dir, appVersion: '1.0.0', profile: { name: 'Classic Medieval', mods: ['A'], builtIn: true }, mods: [{ uid: 'A', name: 'SuiteHub', version: '0.1.0', suite: true }], now: new Date('2026-12-01T10:00:00Z') })
    expect(info.world.name.length).toBeGreaterThan(0)
    const files = readZip(zip)
    expect([...files.keys()].sort()).toEqual(['map.meta', 'map.wbox', 'preview.png', 'preview_small.png', 'readme.txt', 'share.json'])
    expect(files.get('map.wbox')).toEqual(readFileSync(join(dir, SLOT_FILES.map)))
    expect(files.get('readme.txt')!.toString()).toMatch(/Import shared world/)
    const opened = openShare(zip)
    expect(opened.info.profile?.name).toBe('Classic Medieval')
    expect(opened.info.mods[0].name).toBe('SuiteHub')
    expect(opened.preview).not.toBeNull()
  })

  it('refuses files that are not shared worlds', () => {
    expect(() => openShare(writeZip([{ name: 'readme.txt', data: Buffer.from('hi') }]))).toThrow(/no map.wbox/)
    expect(() => openShare(writeZip([{ name: 'map.wbox', data: Buffer.from('plain text') }]))).toThrow(/isn't a WorldBox save/)
    expect(() => openShare(writeZip([{ name: 'map.wbox', data: deflateSync(Buffer.from('not json')) }]))).toThrow(/isn't a WorldBox save/)
    const newer = writeZip([{ name: 'map.wbox', data: deflateSync(Buffer.from('{"saveVersion":17}')) }, { name: 'share.json', data: Buffer.from('{"format":99}') }])
    expect(() => openShare(newer)).toThrow(/newer/)
  })

  it('treats share.json as untrusted data', () => {
    const info = cleanInfo({ world: { name: 'x'.repeat(500) }, mods: [{ uid: 'A', name: 5 }, 'junk', { name: 'no uid' }], profile: { name: 'P', mods: ['A', 7] } })
    expect(info.world.name.length).toBe(80)
    expect(info.mods).toEqual([{ uid: 'A', name: '', version: '', suite: false }])
    expect(info.profile?.mods).toEqual(['A'])
  })

  it('compares the shared mods with what is on here', () => {
    const info = cleanInfo({ mods: [{ uid: 'A', name: 'A' }, { uid: 'B', name: 'B' }] })
    expect(modDiff(info, ['A', 'C'])).toEqual({ missing: [{ uid: 'B', name: 'B', version: '', suite: false }], extra: ['C'] })
  })
})
