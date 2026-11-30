import type { ReactNode } from 'react'

// A page whose feature lands in the next step: says what it will do
export default function ComingSoon({ icon, title, points }: { icon: ReactNode; title: string; points: string[] }) {
  return (
    <div className="card p-8 max-w-2xl">
      <div className="flex items-center gap-3 mb-4">
        <div className="w-11 h-11 rounded-lg bg-wb-mauve/15 text-wb-mauve flex items-center justify-center">{icon}</div>
        <div>
          <h2 className="text-base font-semibold text-wb-text">{title}</h2>
          <p className="text-xs text-wb-overlay1">Being built, coming in an update</p>
        </div>
      </div>
      <ul className="space-y-1.5 text-sm text-wb-subtext0">
        {points.map(p => (
          <li key={p} className="flex gap-2"><span className="text-wb-mauve">•</span><span>{p}</span></li>
        ))}
      </ul>
    </div>
  )
}
