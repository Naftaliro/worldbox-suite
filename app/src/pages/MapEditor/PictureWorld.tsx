import { useEffect, useMemo, useRef, useState } from 'react'
import { Dices, ImagePlus, Loader2, Globe2 } from 'lucide-react'
import type { MapSource } from '../../../electron/ipc/mapEditorTypes'
import { MAX_BLANK_CHUNKS } from '../../../electron/ipc/mapEditorTypes'
import { colorsToTiles, earthlikeHeights, heightsToTiles, luminance, waterShare, DEFAULT_HEIGHT_OPTIONS, type BiomeMix, type TileCells } from '../../../shared/wbox/imageWorld'
import { useMapStore } from './useMapStore'

type From = 'earth' | 'picture'
type Mode = 'height' | 'color'

interface Picture {
  name: string
  rgba: Uint8ClampedArray
  w: number
  h: number
}

const SIZES = [
  { label: 'Standard', w: 4, h: 4 },
  { label: 'Wide', w: 8, h: 4 },
  { label: 'Large', w: 8, h: 8 },
  { label: 'Colossal', w: 12, h: 12 },
  { label: 'Continental', w: 16, h: 16 },
  { label: 'Planet', w: 24, h: 12 },
  { label: 'Leviathan', w: 24, h: 24 },
]

const MIXES: { id: BiomeMix; label: string }[] = [
  { id: 'earth', label: 'Earth-like (by latitude)' },
  { id: 'temperate', label: 'Temperate forests' },
  { id: 'lush', label: 'Lush and green' },
  { id: 'arid', label: 'Deserts and badlands' },
  { id: 'frozen', label: 'Ice age' },
  { id: 'fantasy', label: 'Fantasy (enchanted, candy, crystal...)' },
]

/** Live preview resolution: the whole world shrunk to at most this many tiles across */
const PREVIEW_TILES = 256
/** Biggest picture kept in memory (bigger ones are scaled down when read) */
const MAX_PICTURE = 4096

export default function PictureWorld({ onOpen, busy }: { onOpen: (src: MapSource, label: string) => Promise<void>; busy: boolean }) {
  const colors = useMapStore(s => s.catalog?.colors)
  const [from, setFrom] = useState<From>('earth')
  const [mode, setMode] = useState<Mode>('height')
  const [pic, setPic] = useState<Picture | null>(null)
  const [size, setSize] = useState({ w: 8, h: 4 })
  const [sea, setSea] = useState(DEFAULT_HEIGHT_OPTIONS.seaLevel)
  const [mtn, setMtn] = useState(DEFAULT_HEIGHT_OPTIONS.mountains)
  const [mix, setMix] = useState<BiomeMix>('earth')
  const [seed, setSeed] = useState(() => 1 + Math.floor(Math.random() * 99999))
  const [invert, setInvert] = useState(false)
  const [name, setName] = useState('')
  const [error, setError] = useState('')
  const [making, setMaking] = useState(false)
  const canvasRef = useRef<HTMLCanvasElement>(null)

  // color maps use the tile colors the editor paints with (no roads, fields or walls)
  const tileColors = useMemo(() => {
    const out: Record<string, number> = {}
    for (const [n, c] of Object.entries(colors ?? {})) if (!/road|field|wall/.test(n)) out[n] = c
    return out
  }, [colors])

  const build = (w: number, h: number): TileCells => {
    const opts = { seaLevel: sea, mountains: mtn, biomes: mix, seed }
    if (from === 'earth') return heightsToTiles(earthlikeHeights(w, h, seed), w, h, opts)
    if (!pic) throw new Error('Pick a picture first.')
    if (mode === 'color') return colorsToTiles(pic.rgba, pic.w, pic.h, w, h, tileColors)
    const lum = luminance(pic.rgba, pic.w, pic.h, w, h)
    if (invert) for (let i = 0; i < lum.length; i++) lum[i] = 1 - lum[i]
    return heightsToTiles(lum, w, h, opts)
  }

  // the live preview, at a small size, after the sliders settle
  const [preview, setPreview] = useState<{ water: number } | null>(null)
  useEffect(() => {
    if (from === 'picture' && !pic) { setPreview(null); return }
    const t = setTimeout(() => {
      try {
        const scale = Math.min(1, PREVIEW_TILES / Math.max(size.w * 64, size.h * 64))
        const w = Math.max(16, Math.round(size.w * 64 * scale))
        const h = Math.max(16, Math.round(size.h * 64 * scale))
        const cells = build(w, h)
        draw(canvasRef.current, cells, colors ?? {})
        setPreview({ water: waterShare(cells) })
        setError('')
      } catch (e) {
        setError((e as Error).message)
      }
    }, 120)
    return () => clearTimeout(t)
  }, [from, mode, pic, size.w, size.h, sea, mtn, mix, seed, invert, colors])

  const readPicture = async (file: File) => {
    setError('')
    try {
      const bmp = await createImageBitmap(file)
      const k = Math.min(1, MAX_PICTURE / Math.max(bmp.width, bmp.height))
      const w = Math.max(1, Math.round(bmp.width * k))
      const h = Math.max(1, Math.round(bmp.height * k))
      const c = document.createElement('canvas')
      c.width = w
      c.height = h
      const ctx = c.getContext('2d', { willReadFrequently: true })!
      ctx.imageSmoothingEnabled = k < 1
      ctx.drawImage(bmp, 0, 0, w, h)
      bmp.close()
      const rgba = ctx.getImageData(0, 0, w, h).data
      setPic({ name: file.name, rgba, w, h })
      if (!name) setName(file.name.replace(/\.[^.]+$/, '').slice(0, 40))
      // keep the picture's shape: fit its aspect into the chosen width
      const aspect = w / h
      setSize(s => {
        const cw = Math.max(1, Math.min(MAX_BLANK_CHUNKS, s.w))
        const ch = Math.max(1, Math.min(MAX_BLANK_CHUNKS, Math.round(cw / aspect)))
        return { w: cw, h: ch }
      })
    } catch {
      setError("That file couldn't be read as a picture. PNG, JPG, WebP and BMP work.")
    }
  }

  const create = async () => {
    setMaking(true)
    setError('')
    try {
      // the full-size world: built here (the preview was only a sketch of it)
      await new Promise(r => setTimeout(r, 30))
      const cells = build(size.w * 64, size.h * 64)
      const n = name.trim() || (from === 'earth' ? 'New Earth' : 'Painted World')
      await onOpen({ kind: 'cells', name: n, width: cells.width, height: cells.height, palette: cells.palette, cells: cells.cells }, n)
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setMaking(false)
    }
  }

  const Seg = ({ on, onClick, children }: { on: boolean; onClick: () => void; children: React.ReactNode }) => (
    <button onClick={onClick} aria-pressed={on} className={`px-3 py-1.5 rounded-md border text-sm flex items-center gap-1.5 ${on ? 'border-wb-mauve bg-wb-mauve/10 text-wb-text' : 'border-wb-surface0 bg-wb-mantle text-wb-subtext0 hover:text-wb-text'}`}>{children}</button>
  )

  return (
    <div className="grid grid-cols-[1fr_300px] gap-5">
      <div className="space-y-4 min-w-0">
        <div className="flex gap-2 flex-wrap">
          <Seg on={from === 'earth'} onClick={() => setFrom('earth')}><Globe2 size={14} /> Earth-like planet</Seg>
          <Seg on={from === 'picture'} onClick={() => setFrom('picture')}><ImagePlus size={14} /> From a picture</Seg>
        </div>

        {from === 'earth' && (
          <p className="text-xs text-wb-subtext0">A new planet with continents, oceans, polar ice and mountain ranges, made from noise. Re-roll until you like one.</p>
        )}

        {from === 'picture' && (
          <div className="space-y-2">
            <label className="btn-outline !py-1.5 cursor-pointer inline-flex">
              <ImagePlus size={14} /> {pic ? 'Pick another picture…' : 'Pick a picture…'}
              <input type="file" accept="image/png,image/jpeg,image/webp,image/bmp" className="hidden" onChange={e => { const f = e.target.files?.[0]; if (f) void readPicture(f); e.target.value = '' }} />
            </label>
            {pic && <span className="text-xs text-wb-overlay1 ml-2">{pic.name} · {pic.w}x{pic.h}</span>}
            <div className="flex gap-2">
              <Seg on={mode === 'height'} onClick={() => setMode('height')}>Heightmap</Seg>
              <Seg on={mode === 'color'} onClick={() => setMode('color')}>Color map</Seg>
            </div>
            <p className="text-xs text-wb-subtext0">
              {mode === 'height'
                ? 'Bright is high, dark is low: any grayscale heightmap works, and so does a photo or a sketch. Transparent parts become sea.'
                : "Each pixel becomes the tile whose color is closest, so paint with WorldBox's own colors (blue sea, yellow sand, green grass...)."}
            </p>
            {mode === 'height' && (
              <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={invert} onChange={e => setInvert(e.target.checked)} /> Dark is high (flip it)</label>
            )}
          </div>
        )}

        <div>
          <span className="label">Size</span>
          <div className="grid grid-cols-4 gap-2">
            {SIZES.map(s => (
              <button key={s.label} onClick={() => setSize({ w: s.w, h: s.h })} aria-pressed={size.w === s.w && size.h === s.h}
                className={`p-2 rounded-lg border text-left ${size.w === s.w && size.h === s.h ? 'border-wb-mauve bg-wb-mauve/10' : 'border-wb-surface0 bg-wb-mantle hover:border-wb-surface2'}`}>
                <div className="text-sm">{s.label}</div>
                <div className="text-[11px] text-wb-overlay1">{s.w}x{s.h} chunks</div>
              </button>
            ))}
          </div>
          <div className="flex items-center gap-2 mt-2 text-sm">
            <span className="text-wb-subtext0">Custom:</span>
            <input type="number" min={1} max={MAX_BLANK_CHUNKS} value={size.w} onChange={e => setSize(s => ({ ...s, w: chunks(e.target.value) }))} className="input !w-20 !py-1" aria-label="Width in chunks" />
            <span>x</span>
            <input type="number" min={1} max={MAX_BLANK_CHUNKS} value={size.h} onChange={e => setSize(s => ({ ...s, h: chunks(e.target.value) }))} className="input !w-20 !py-1" aria-label="Height in chunks" />
            <span className="text-wb-overlay1">chunks</span>
          </div>
          {(size.w > 8 || size.h > 8) && <p className="text-xs text-wb-yellow mt-1">Worlds bigger than 8x8 chunks need the CoreScale mod to play well.</p>}
        </div>

        {(from === 'earth' || mode === 'height') && (
          <div className="grid grid-cols-2 gap-4">
            <Slider label={`Sea level: ${Math.round(sea * 100)}%`} value={sea} onChange={setSea} />
            <Slider label={`Mountains: ${Math.round(mtn * 100)}%`} value={mtn} onChange={setMtn} />
            <label className="block">
              <span className="label">Biomes</span>
              <select className="input !py-1" value={mix} onChange={e => setMix(e.target.value as BiomeMix)}>
                {MIXES.map(m => <option key={m.id} value={m.id}>{m.label}</option>)}
              </select>
            </label>
            <div>
              <span className="label">Seed</span>
              <div className="flex gap-1">
                <input type="number" className="input !py-1" value={seed} min={1} max={2 ** 31 - 1} onChange={e => setSeed(Math.max(1, Math.trunc(Number(e.target.value)) || 1))} aria-label="Seed" />
                <button className="btn-outline !px-2.5 !py-1" title={from === 'earth' ? 'A new planet' : 'New biome layout'} onClick={() => setSeed(1 + Math.floor(Math.random() * 2 ** 30))}><Dices size={15} /></button>
              </div>
            </div>
          </div>
        )}

        <label className="block">
          <span className="label">World name</span>
          <input className="input" value={name} maxLength={80} placeholder={from === 'earth' ? 'New Earth' : 'Painted World'} onChange={e => setName(e.target.value)} />
        </label>
      </div>

      <div className="space-y-2">
        <span className="label">Preview</span>
        <div className="rounded-lg bg-wb-crust border border-wb-surface0 p-2 flex items-center justify-center min-h-[160px]">
          {from === 'picture' && !pic ? <span className="text-xs text-wb-overlay1">Pick a picture to see it here.</span> : <canvas ref={canvasRef} className="max-w-full pixelated" style={{ imageRendering: 'pixelated' }} />}
        </div>
        {preview && <p className="text-xs text-wb-overlay1">{size.w * 64}x{size.h * 64} tiles · {Math.round(preview.water * 100)}% water</p>}
        <button className="btn-primary w-full justify-center" disabled={busy || making || (from === 'picture' && !pic)} onClick={create}>
          {(busy || making) && <Loader2 size={14} className="animate-spin" />} Create and open in the editor
        </button>
        <p className="text-[11px] text-wb-overlay1">It opens as a new world: nothing is saved until you save it to a slot or a file.</p>
        {error && <p className="text-sm text-wb-red" role="alert">{error}</p>}
      </div>
    </div>
  )
}

function Slider({ label, value, onChange }: { label: string; value: number; onChange: (v: number) => void }) {
  return (
    <label className="block">
      <span className="label">{label}</span>
      <input type="range" min={0} max={100} value={Math.round(value * 100)} onChange={e => onChange(Number(e.target.value) / 100)} className="w-full accent-[#cba6f7]" aria-label={label} />
    </label>
  )
}

function chunks(v: string): number {
  const n = Math.trunc(Number(v))
  return Number.isFinite(n) ? Math.max(1, Math.min(MAX_BLANK_CHUNKS, n)) : 4
}

/** Tiles onto a canvas, top row first (game y = 0 is the bottom) */
function draw(c: HTMLCanvasElement | null, t: TileCells, colors: Record<string, number>) {
  if (!c) return
  c.width = t.width
  c.height = t.height
  const ctx = c.getContext('2d')!
  const img = ctx.createImageData(t.width, t.height)
  const pal = t.palette.map(n => colors[n] ?? fallbackColor(n))
  for (let y = 0; y < t.height; y++) {
    const row = (t.height - 1 - y) * t.width
    for (let x = 0; x < t.width; x++) {
      const rgb = pal[t.cells[y * t.width + x]]
      const p = (row + x) * 4
      img.data[p] = (rgb >> 16) & 255
      img.data[p + 1] = (rgb >> 8) & 255
      img.data[p + 2] = rgb & 255
      img.data[p + 3] = 255
    }
  }
  ctx.putImageData(img, 0, 0)
  const scale = Math.max(1, Math.floor(280 / Math.max(t.width, t.height)))
  c.style.width = `${t.width * scale}px`
  c.style.height = `${t.height * scale}px`
}

function fallbackColor(n: string): number {
  if (n.includes('deep')) return 0x1e3a6e
  if (n.includes('ocean')) return 0x2f5aa0
  if (n.includes('water')) return 0x4a80c8
  if (n.startsWith('sand')) return 0xe6d39a
  if (n === 'summit') return 0xf0f0f0
  if (n === 'mountains') return 0x6c6c6c
  if (n === 'hills') return 0x8a7a5a
  return 0x5a9a40
}
