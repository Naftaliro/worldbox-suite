import { useEffect, useState } from 'react'
import { Gauge, Leaf, Swords, Hourglass, Flame, Sparkles, Undo2, Loader2, ArrowRight, X } from 'lucide-react'
import type { PresetInfo, PresetPreview, PresetBackupInfo } from '../../electron/ipc/presetsCore'

type Act = (key: string, fn: () => Promise<{ success: boolean; message?: string }>, ok?: string) => Promise<void>

const ICONS: Record<string, React.ReactNode> = {
  classic: <Sparkles size={16} />,
  'peaceful-sandbox': <Leaf size={16} />,
  'endless-wars': <Swords size={16} />,
  'long-chronicle': <Hourglass size={16} />,
  chaos: <Flame size={16} />,
}

function show(v: unknown): string {
  if (v === undefined) return 'default'
  if (typeof v === 'boolean') return v ? 'on' : 'off'
  if (typeof v === 'number') return Number.isInteger(v) ? String(v) : String(Math.round(v * 1000) / 1000)
  return String(v)
}

/** Difficulty & pace presets on the Mods page: pick one, see exactly what it changes, apply, undo. */
export default function PresetsCard({ disabled, pending, act }: { disabled: boolean; pending: string | null; act: Act }) {
  const [presets, setPresets] = useState<PresetInfo[]>([])
  const [last, setLast] = useState<PresetBackupInfo | null>(null)
  const [preview, setPreview] = useState<PresetPreview | null>(null)
  const [loading, setLoading] = useState<string | null>(null)

  const load = async () => {
    const r = await window.electronAPI.mods.listPresets()
    setPresets(r.presets)
    setLast(r.lastApplied)
  }
  useEffect(() => { void load() }, [])

  const open = async (id: string) => {
    setLoading(id)
    try { setPreview(await window.electronAPI.mods.previewPreset(id)) } finally { setLoading(null) }
  }

  const apply = async () => {
    if (!preview) return
    const name = preview.preset.name
    await act('preset', () => window.electronAPI.mods.applyPreset(preview.preset.id), `${name} applied. It takes effect the next time WorldBox starts.`)
    setPreview(null)
    await load()
  }

  const undo = async () => {
    await act('preset', () => window.electronAPI.mods.undoPreset())
    await load()
  }

  // group the change list by mod
  const byMod = new Map<string, NonNullable<typeof preview>['changes']>()
  for (const c of preview?.changes ?? []) byMod.set(c.folder, [...(byMod.get(c.folder) ?? []), c])

  return (
    <section className="card p-4">
      <div className="flex items-center gap-2 flex-wrap">
        <div className="flex items-center gap-2 text-sm font-semibold text-wb-text"><Gauge size={15} className="text-wb-mauve" /> Difficulty &amp; pace</div>
        <span className="text-xs text-wb-overlay1">Sets a group of suite mod settings at once. Your other settings stay as they are.</span>
        {last && (
          <button onClick={() => void undo()} disabled={disabled} className="btn-ghost text-xs py-1 ml-auto" title={`Put the settings back to how they were before ${last.presetName}`}>
            {pending === 'preset' ? <Loader2 size={13} className="animate-spin" /> : <Undo2 size={13} />} Undo {last.presetName}
          </button>
        )}
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-2 mt-3">
        {presets.map(p => {
          const active = preview?.preset.id === p.id
          return (
            <button
              key={p.id}
              onClick={() => (active ? setPreview(null) : void open(p.id))}
              disabled={disabled}
              aria-pressed={active}
              className={`text-left rounded-lg border px-3 py-2.5 transition-colors ${active ? 'border-wb-mauve bg-wb-mauve/10' : 'border-wb-surface1 hover:border-wb-overlay0 bg-wb-mantle'} disabled:opacity-50`}
            >
              <div className="flex items-center gap-2 text-sm font-medium text-wb-text">
                <span className={active ? 'text-wb-mauve' : 'text-wb-subtext0'}>{loading === p.id ? <Loader2 size={16} className="animate-spin" /> : ICONS[p.id] ?? <Sparkles size={16} />}</span>
                {p.name}
              </div>
              <div className="text-xs text-wb-overlay1 mt-0.5">{p.tagline}</div>
            </button>
          )
        })}
      </div>

      {preview && (
        <div className="mt-3 rounded-lg border border-wb-surface1 bg-wb-mantle p-3">
          <div className="flex items-start gap-2">
            <p className="text-sm text-wb-subtext0 flex-1">{preview.preset.description}</p>
            <button onClick={() => setPreview(null)} className="btn-ghost p-1" title="Close"><X size={14} /></button>
          </div>

          {preview.changes.length === 0 ? (
            <p className="text-sm text-wb-green mt-2">Your settings already match {preview.preset.name}.</p>
          ) : (
            <div className="mt-2 space-y-2 max-h-72 overflow-auto pr-1">
              {[...byMod.entries()].map(([mod, changes]) => (
                <div key={mod}>
                  <div className="text-xs font-semibold text-wb-subtext1">{mod}</div>
                  <ul className="mt-0.5">
                    {changes.map(c => (
                      <li key={`${c.fileName}:${c.key}`} className="flex items-center gap-2 text-xs py-0.5">
                        <span className="text-wb-text flex-1 min-w-0 truncate" title={c.key}>{c.label}</span>
                        <span className="text-wb-overlay1 tabular-nums">{show(c.from)}</span>
                        <ArrowRight size={11} className="text-wb-overlay0" />
                        <span className="text-wb-mauve tabular-nums font-medium">{show(c.to)}</span>
                      </li>
                    ))}
                  </ul>
                </div>
              ))}
            </div>
          )}
          {preview.skipped.length > 0 && (
            <p className="text-xs text-wb-overlay1 mt-2">Not installed, so left alone: {preview.skipped.join(', ')}.</p>
          )}

          <div className="flex items-center gap-2 mt-3">
            <button onClick={() => void apply()} disabled={disabled || preview.changes.length === 0} className="btn-primary py-1.5">
              {pending === 'preset' ? <Loader2 size={14} className="animate-spin" /> : null} Apply {preview.preset.name}
            </button>
            <span className="text-xs text-wb-overlay1">{preview.changes.length} change{preview.changes.length === 1 ? '' : 's'}. You can undo it afterwards.</span>
          </div>
        </div>
      )}
    </section>
  )
}
