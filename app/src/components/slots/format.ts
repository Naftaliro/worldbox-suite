const MIN = 60_000
const HOUR = 60 * MIN
const DAY = 24 * HOUR

export function formatBytes(n: number): string {
  if (n < 1024) return `${n} B`
  if (n < 1024 * 1024) return `${(n / 1024).toFixed(0)} KB`
  if (n < 1024 * 1024 * 1024) return `${(n / 1024 / 1024).toFixed(1)} MB`
  return `${(n / 1024 / 1024 / 1024).toFixed(2)} GB`
}

export function ago(ms: number, now = Date.now()): string {
  const d = Math.max(0, now - ms)
  if (d < MIN) return 'just now'
  if (d < HOUR) return `${Math.round(d / MIN)} min ago`
  if (d < DAY) { const h = Math.round(d / HOUR); return `${h} hour${h === 1 ? '' : 's'} ago` }
  const days = Math.round(d / DAY)
  return `${days} day${days === 1 ? '' : 's'} ago`
}

const sameDay = (a: Date, b: Date) => a.getFullYear() === b.getFullYear() && a.getMonth() === b.getMonth() && a.getDate() === b.getDate()

export function whenLabel(ms: number, now = Date.now()): string {
  const d = new Date(ms)
  const time = d.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })
  const day = sameDay(d, new Date(now)) ? 'Today' : sameDay(d, new Date(now - DAY)) ? 'Yesterday' : d.toLocaleDateString([], { weekday: 'short', month: 'short', day: 'numeric' })
  return `${day} ${time}`
}

export function dayLabel(ms: number, now = Date.now()): string {
  const d = new Date(ms)
  if (sameDay(d, new Date(now))) return 'Today'
  if (sameDay(d, new Date(now - DAY))) return 'Yesterday'
  return d.toLocaleDateString([], { weekday: 'long', month: 'long', day: 'numeric' })
}

/** Snapshot reasons as people would say them */
export function reasonLabel(reason: string): string {
  const r = reason.trim()
  if (!r) return 'Snapshot'
  if (r === 'taken by hand') return 'Made by you'
  if (r === 'before editing in Save Slots') return 'Before editing the world'
  if (r === 'before importing a world') return 'Before importing a world'
  if (r === 'before clearing the slot') return 'Before clearing the slot'
  if (r === 'before writing the slot') return 'Before the slot was replaced'
  let m = /^before copying slot (\d+) here$/.exec(r)
  if (m) return `Before slot ${m[1]} was copied here`
  m = /^before restoring autosave (.+)$/.exec(r)
  if (m) return 'Before an autosave was restored'
  if (r.startsWith('before restoring ')) return 'Before a rollback (undo point)'
  return r[0].toUpperCase() + r.slice(1)
}

export function ageLabel(id?: string): string {
  if (!id) return ''
  const t = id.replace(/^age_/, '').replace(/_/g, ' ')
  return `Age of ${t[0]?.toUpperCase() ?? ''}${t.slice(1)}`
}
