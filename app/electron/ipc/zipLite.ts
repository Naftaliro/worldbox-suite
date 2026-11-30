// Just enough ZIP for .wbshare files: write a few named entries (deflated), read them back.
// Reading is strict and bounded: flat file names only (no folders, no "..", no drive letters),
// a cap on entries and on unpacked size, CRCs checked. Anything else is refused, so a crafted
// archive can't write outside where we put it or unpack into gigabytes.

import { deflateRawSync, inflateRawSync } from 'zlib'

const CRC_TABLE = (() => {
  const t = new Uint32Array(256)
  for (let n = 0; n < 256; n++) {
    let c = n
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1
    t[n] = c >>> 0
  }
  return t
})()

export function crc32(buf: Uint8Array): number {
  let c = 0xffffffff
  for (let i = 0; i < buf.length; i++) c = CRC_TABLE[(c ^ buf[i]) & 0xff] ^ (c >>> 8)
  return (c ^ 0xffffffff) >>> 0
}

export interface ZipEntry {
  name: string
  data: Buffer
}

/** Flat names only: letters, digits, dot, dash, underscore */
export const ZIP_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$/

function dosTime(d: Date): { time: number; date: number } {
  return {
    time: (d.getHours() << 11) | (d.getMinutes() << 5) | Math.floor(d.getSeconds() / 2),
    date: (Math.max(0, d.getFullYear() - 1980) << 9) | ((d.getMonth() + 1) << 5) | d.getDate(),
  }
}

export function writeZip(entries: ZipEntry[], when = new Date()): Buffer {
  const { time, date } = dosTime(when)
  const locals: Buffer[] = []
  const centrals: Buffer[] = []
  let offset = 0
  for (const e of entries) {
    if (!ZIP_NAME.test(e.name)) throw new Error(`Bad file name in archive: ${e.name}`)
    const name = Buffer.from(e.name, 'utf8')
    const crc = crc32(e.data)
    // already-compressed data (zlib .wbox, PNG) barely shrinks: store it
    const packed = deflateRawSync(e.data, { level: 6 })
    const useStore = packed.length >= e.data.length
    const body = useStore ? e.data : packed
    const method = useStore ? 0 : 8
    const local = Buffer.alloc(30)
    local.writeUInt32LE(0x04034b50, 0)
    local.writeUInt16LE(20, 4)
    local.writeUInt16LE(0x0800, 6) // UTF-8 names
    local.writeUInt16LE(method, 8)
    local.writeUInt16LE(time, 10)
    local.writeUInt16LE(date, 12)
    local.writeUInt32LE(crc, 14)
    local.writeUInt32LE(body.length, 18)
    local.writeUInt32LE(e.data.length, 22)
    local.writeUInt16LE(name.length, 26)
    local.writeUInt16LE(0, 28)
    locals.push(local, name, body)
    const central = Buffer.alloc(46)
    central.writeUInt32LE(0x02014b50, 0)
    central.writeUInt16LE(20, 4)
    central.writeUInt16LE(20, 6)
    central.writeUInt16LE(0x0800, 8)
    central.writeUInt16LE(method, 10)
    central.writeUInt16LE(time, 12)
    central.writeUInt16LE(date, 14)
    central.writeUInt32LE(crc, 16)
    central.writeUInt32LE(body.length, 20)
    central.writeUInt32LE(e.data.length, 24)
    central.writeUInt16LE(name.length, 28)
    central.writeUInt32LE(offset, 42)
    centrals.push(central, name)
    offset += 30 + name.length + body.length
  }
  const cd = Buffer.concat(centrals)
  const end = Buffer.alloc(22)
  end.writeUInt32LE(0x06054b50, 0)
  end.writeUInt16LE(entries.length, 8)
  end.writeUInt16LE(entries.length, 10)
  end.writeUInt32LE(cd.length, 12)
  end.writeUInt32LE(offset, 16)
  return Buffer.concat([...locals, cd, end])
}

export interface ReadZipLimits {
  maxEntries?: number
  /** per entry, unpacked */
  maxEntryBytes?: number
  /** all entries together, unpacked */
  maxTotalBytes?: number
}

/** Every entry of a zip, by name. Throws on anything outside the limits or not well-formed. */
export function readZip(buf: Buffer, limits: ReadZipLimits = {}): Map<string, Buffer> {
  const maxEntries = limits.maxEntries ?? 32
  const maxEntry = limits.maxEntryBytes ?? 256 * 1024 * 1024
  const maxTotal = limits.maxTotalBytes ?? 512 * 1024 * 1024
  // end of central directory: the last 22+ bytes (no comment support needed, but allow one)
  let eocd = -1
  for (let i = buf.length - 22; i >= Math.max(0, buf.length - 22 - 65535); i--) {
    if (buf.readUInt32LE(i) === 0x06054b50) { eocd = i; break }
  }
  if (eocd < 0) throw new Error("That file isn't a shared world (not a zip).")
  const count = buf.readUInt16LE(eocd + 10)
  const cdSize = buf.readUInt32LE(eocd + 12)
  const cdOff = buf.readUInt32LE(eocd + 16)
  if (count > maxEntries) throw new Error('The shared world has too many files in it.')
  if (cdOff + cdSize > eocd) throw new Error('The shared world file is damaged.')
  const out = new Map<string, Buffer>()
  let total = 0
  let p = cdOff
  for (let i = 0; i < count; i++) {
    if (p + 46 > buf.length || buf.readUInt32LE(p) !== 0x02014b50) throw new Error('The shared world file is damaged.')
    const flags = buf.readUInt16LE(p + 8)
    const method = buf.readUInt16LE(p + 10)
    const crc = buf.readUInt32LE(p + 16)
    const csize = buf.readUInt32LE(p + 20)
    const usize = buf.readUInt32LE(p + 24)
    const nlen = buf.readUInt16LE(p + 28)
    const xlen = buf.readUInt16LE(p + 30)
    const clen = buf.readUInt16LE(p + 32)
    const loff = buf.readUInt32LE(p + 42)
    const name = buf.subarray(p + 46, p + 46 + nlen).toString('utf8')
    p += 46 + nlen + xlen + clen
    if (!ZIP_NAME.test(name)) throw new Error(`The shared world has a file it shouldn't: ${name.slice(0, 60)}`)
    if (flags & 1) throw new Error('The shared world is encrypted.')
    if (method !== 0 && method !== 8) throw new Error('The shared world uses an unknown compression.')
    if (usize > maxEntry) throw new Error(`${name} in the shared world is too big.`)
    total += usize
    if (total > maxTotal) throw new Error('The shared world is too big.')
    if (out.has(name)) throw new Error(`The shared world has ${name} twice.`)
    if (loff + 30 > buf.length || buf.readUInt32LE(loff) !== 0x04034b50) throw new Error('The shared world file is damaged.')
    const lnlen = buf.readUInt16LE(loff + 26)
    const lxlen = buf.readUInt16LE(loff + 28)
    const start = loff + 30 + lnlen + lxlen
    if (start + csize > buf.length) throw new Error('The shared world file is damaged.')
    const raw = buf.subarray(start, start + csize)
    const data = method === 0 ? Buffer.from(raw) : inflateRawSync(raw, { maxOutputLength: Math.max(1, usize) })
    if (data.length !== usize || crc32(data) !== crc) throw new Error(`${name} in the shared world is damaged.`)
    out.set(name, data)
  }
  return out
}
