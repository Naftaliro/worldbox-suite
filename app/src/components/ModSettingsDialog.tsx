import { useEffect, useMemo, useState } from 'react'
import { X, Save, RotateCcw, Loader2, AlertTriangle } from 'lucide-react'
import { humanize } from '../store/useModsStore'
import { useLeaveGuard } from '../lib/leaveGuard'
import ConfirmDialog from './ConfirmDialog'
import type { ModSettingsFile } from '../../electron/ipc/modsCore'

type Field = ModSettingsFile['fields'][number]
type KeyCode = { name: string; value: number }

// Fields the app looks after itself, so they aren't offered here (AutoUpdateMods only exists in
// SuiteHub before 1.2; the app still switches the old in-game updater off in such installs)
const MANAGED_BY_APP: Record<string, string> = {
  AutoUpdateMods: 'WorldBox Studio keeps the suite up to date, so the in-game updater stays off.',
}

// A form for one suite mod's settings file(s), built from the mod's own C# config class
export default function ModSettingsDialog({ uid, name, onClose }: { uid: string; name: string; onClose: () => void }) {
  const [files, setFiles] = useState<ModSettingsFile[] | null>(null)
  const [keyCodes, setKeyCodes] = useState<KeyCode[]>([])
  const [tab, setTab] = useState(0)
  const [edits, setEdits] = useState<Record<string, Record<string, unknown>>>({})
  const [errors, setErrors] = useState<Record<string, string>>({})
  const [message, setMessage] = useState<{ text: string; bad?: boolean } | null>(null)
  const [saving, setSaving] = useState(false)
  const [askLeave, setAskLeave] = useState(false)
  const [askReset, setAskReset] = useState(false)

  const load = async () => {
    const res = await window.electronAPI.mods.getSettings(uid)
    setFiles(res?.files ?? [])
    setKeyCodes(res?.keyCodes ?? [])
    setEdits({})
    setErrors({})
  }
  useEffect(() => { void load() }, [uid])

  const file = files?.[tab]
  const dirty = Object.values(edits).some(e => Object.keys(e).length > 0)
  const { leave, stay } = useLeaveGuard(dirty, () => setAskLeave(true))

  const value = (f: Field) => (file && f.name in (edits[file.fileName] ?? {}) ? edits[file.fileName][f.name] : file?.values[f.name])
  const setValue = (f: Field, v: unknown) => {
    if (!file) return
    setMessage(null)
    setErrors(e => { const n = { ...e }; delete n[f.name]; return n })
    setEdits(e => ({ ...e, [file.fileName]: { ...(e[file.fileName] ?? {}), [f.name]: v } }))
  }

  const grouped = useMemo(() => {
    const out: { section: string; fields: Field[] }[] = []
    for (const f of file?.fields ?? []) {
      if (f.name in MANAGED_BY_APP) continue
      const sec = f.section || ''
      const g = out.find(x => x.section === sec) ?? (out.push({ section: sec, fields: [] }), out[out.length - 1])
      g.fields.push(f)
    }
    return out
  }, [file])

  const save = async () => {
    if (!file) return
    setSaving(true)
    try {
      const res = await window.electronAPI.mods.saveSettings(uid, file.fileName, { ...file.values, ...(edits[file.fileName] ?? {}) })
      if (res.success) {
        setMessage({ text: 'Saved. The change applies the next time WorldBox starts.' })
        await load()
      } else {
        setErrors(res.errors ?? {})
        setMessage({ text: res.message || "Couldn't save.", bad: true })
      }
    } finally { setSaving(false) }
  }

  const reset = async () => {
    if (!file) return
    setAskReset(false)
    setSaving(true)
    try {
      const res = await window.electronAPI.mods.saveSettings(uid, file.fileName, {}, true)
      setMessage(res.success ? { text: 'Back to the defaults.' } : { text: res.message || "Couldn't reset.", bad: true })
      if (res.success) await load()
    } finally { setSaving(false) }
  }

  const close = () => (dirty ? setAskLeave(true) : onClose())

  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-40" role="dialog" aria-modal="true" aria-labelledby="mod-settings-title">
      <div className="bg-wb-base border border-wb-surface1 rounded-xl w-full max-w-2xl mx-4 shadow-2xl flex flex-col max-h-[85vh]">
        <div className="flex items-center gap-3 px-5 py-4 border-b border-wb-surface0">
          <div className="flex-1 min-w-0">
            <h3 id="mod-settings-title" className="font-semibold text-wb-text">{name} settings</h3>
            <p className="text-xs text-wb-overlay1 mt-0.5">{file ? <span className="font-mono">{file.fileName}</span> : 'Loading...'}{file && !file.exists && ' · not created yet, showing the defaults'}</p>
          </div>
          <button onClick={close} className="text-wb-overlay1 hover:text-wb-text" aria-label="Close"><X size={18} /></button>
        </div>

        {files && files.length > 1 && (
          <div className="flex gap-1 px-5 pt-3">
            {files.map((f, i) => (
              <button key={f.fileName} onClick={() => setTab(i)} className={`px-3 py-1 rounded-md text-xs ${i === tab ? 'bg-wb-mauve/15 text-wb-mauve' : 'text-wb-subtext0 hover:bg-wb-surface0'}`}>{humanize(f.className)}</button>
            ))}
          </div>
        )}

        <div className="flex-1 overflow-y-auto px-5 py-4">
          {!files && <div className="flex justify-center py-10"><Loader2 className="animate-spin text-wb-mauve" /></div>}
          {files && files.length === 0 && <p className="text-sm text-wb-subtext0">This mod has no settings.</p>}
          {file?.parseError && (
            <p className="text-sm text-wb-yellow mb-3 flex gap-2"><AlertTriangle size={16} className="flex-shrink-0 mt-0.5" />The settings file couldn't be read ({file.parseError}). Saving writes a fresh one.</p>
          )}
          {grouped.map(g => (
            <div key={g.section} className="mb-4">
              {g.section && <h4 className="label mb-2">{g.section}</h4>}
              <div className="card divide-y divide-wb-surface0">
                {g.fields.map(f => (
                  <FieldRow key={f.name} field={f} value={value(f)} def={file!.defaults[f.name]} error={errors[f.name]} keyCodes={keyCodes} onChange={v => setValue(f, v)} />
                ))}
              </div>
            </div>
          ))}
          {file?.fields.some(f => f.name in MANAGED_BY_APP) && (
            <p className="text-xs text-wb-overlay1">{Object.entries(MANAGED_BY_APP).filter(([k]) => file.fields.some(f => f.name === k)).map(([, v]) => v).join(' ')}</p>
          )}
        </div>

        <div className="flex items-center gap-3 px-5 py-3 border-t border-wb-surface0">
          {message && <p className={`text-xs flex-1 ${message.bad ? 'text-wb-red' : 'text-wb-green'}`} role="status">{message.text}</p>}
          {!message && <span className="flex-1" />}
          <button onClick={() => setAskReset(true)} disabled={!file || saving} className="btn-ghost"><RotateCcw size={14} /> Defaults</button>
          <button onClick={save} disabled={!file || saving || !dirty} className="btn-primary">{saving ? <Loader2 size={14} className="animate-spin" /> : <Save size={14} />} Save</button>
        </div>
      </div>

      <ConfirmDialog
        isOpen={askLeave}
        title="Leave without saving?"
        message="Your changes to these settings will be lost."
        confirmLabel="Leave"
        danger
        onConfirm={() => { setAskLeave(false); if (!leave()) onClose() }}
        onCancel={() => { setAskLeave(false); stay() }}
      />
      <ConfirmDialog
        isOpen={askReset}
        title="Put every setting back to its default?"
        message="Settings this mod doesn't know about are kept."
        confirmLabel="Reset"
        onConfirm={reset}
        onCancel={() => setAskReset(false)}
      />
    </div>
  )
}

function FieldRow({ field: f, value, def, error, keyCodes, onChange }: { field: Field; value: unknown; def: unknown; error?: string; keyCodes: KeyCode[]; onChange: (v: unknown) => void }) {
  const hint = [f.description, def !== undefined && f.type !== 'map' && f.type !== 'list' ? `Default: ${showDefault(f, def, keyCodes)}` : '', f.min !== undefined || f.max !== undefined ? `Range ${f.min ?? ''}–${f.max ?? ''}` : ''].filter(Boolean).join(' · ')
  return (
    <div className="flex items-center gap-4 px-4 py-2.5">
      <div className="flex-1 min-w-0">
        <div className="text-sm text-wb-text">{humanize(f.name)}</div>
        {hint && <div className="text-xs text-wb-overlay1 mt-0.5">{hint}</div>}
        {error && <div className="text-xs text-wb-red mt-0.5" role="alert">{error}</div>}
      </div>
      <div className="flex-shrink-0 w-52 flex justify-end">
        <Control field={f} value={value} keyCodes={keyCodes} onChange={onChange} />
      </div>
    </div>
  )
}

function showDefault(f: Field, def: unknown, keyCodes: KeyCode[]): string {
  if (f.type === 'bool') return def ? 'on' : 'off'
  if (f.type === 'keycode') return keyCodes.find(k => k.value === def)?.name ?? String(def)
  if (f.type === 'enum') return humanize(f.enumValues?.find(e => e.value === def)?.name ?? String(def))
  return String(def)
}

function Control({ field: f, value, keyCodes, onChange }: { field: Field; value: unknown; keyCodes: KeyCode[]; onChange: (v: unknown) => void }) {
  const label = humanize(f.name)
  switch (f.type) {
    case 'bool':
      return (
        <button role="switch" aria-checked={!!value} aria-label={label} onClick={() => onChange(!value)} className={`toggle-track ${value ? 'bg-wb-mauve' : 'bg-wb-surface1'}`}>
          <span className={`toggle-thumb ${value ? 'translate-x-[18px]' : 'translate-x-0.5'}`} />
        </button>
      )
    case 'enum':
      return (
        <select aria-label={label} className="input py-1.5" value={String(value ?? '')} onChange={e => onChange(Number(e.target.value))}>
          {f.enumValues?.map(e => <option key={e.value} value={e.value}>{humanize(e.name)}</option>)}
        </select>
      )
    case 'keycode':
      return (
        <select aria-label={label} className="input py-1.5" value={String(value ?? 0)} onChange={e => onChange(Number(e.target.value))}>
          {!keyCodes.some(k => k.value === value) && <option value={String(value)}>Key {String(value)}</option>}
          {keyCodes.map(k => <option key={k.value} value={k.value}>{k.name}</option>)}
        </select>
      )
    case 'int':
    case 'float':
      return (
        <input
          aria-label={label}
          type="number"
          className="input py-1.5 text-right"
          value={value === undefined || value === null ? '' : String(value)}
          step={f.type === 'int' ? 1 : 'any'}
          min={f.min}
          max={f.max}
          onChange={e => onChange(e.target.value === '' ? '' : Number.isNaN(Number(e.target.value)) ? e.target.value : Number(e.target.value))}
        />
      )
    case 'string':
      return f.choices ? (
        <select aria-label={label} className="input py-1.5" value={String(value ?? '')} onChange={e => onChange(e.target.value)}>
          {f.choices.map(c => <option key={c} value={c}>{c}</option>)}
        </select>
      ) : (
        <input aria-label={label} className="input py-1.5" value={String(value ?? '')} onChange={e => onChange(e.target.value)} />
      )
    default:
      return <JsonControl label={label} value={value} onChange={onChange} />
  }
}

// lists, maps and anything else: edited as JSON
function JsonControl({ label, value, onChange }: { label: string; value: unknown; onChange: (v: unknown) => void }) {
  const [text, setText] = useState(() => JSON.stringify(value ?? null, null, 1))
  const [bad, setBad] = useState(false)
  return (
    <textarea
      aria-label={label}
      className={`input font-mono text-xs h-20 ${bad ? 'border-wb-red' : ''}`}
      value={text}
      onChange={e => {
        setText(e.target.value)
        try { onChange(JSON.parse(e.target.value)); setBad(false) } catch { setBad(true) }
      }}
    />
  )
}
