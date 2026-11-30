import { useState } from 'react'
import { Brush, Combine } from 'lucide-react'
import PaintView from './MapEditor/PaintView'
import StitchView from './MapEditor/StitchView'

type Tab = 'paint' | 'stitch'

// Paint terrain on a world, or stitch several worlds into one. Both are kept mounted, so the
// open world (and its unsaved-changes guard) stays while you look at the other tab.
export default function MapEditor() {
  const [tab, setTab] = useState<Tab>('paint')
  return (
    <div className="h-full flex flex-col">
      <div className="flex items-center gap-1 px-4 pt-3 pb-2 border-b border-wb-surface0">
        <h1 className="text-base font-semibold mr-3">Map Editor</h1>
        <TabBtn on={tab === 'paint'} onClick={() => setTab('paint')} icon={<Brush size={14} />} label="Paint" />
        <TabBtn on={tab === 'stitch'} onClick={() => setTab('stitch')} icon={<Combine size={14} />} label="Stitch worlds" />
      </div>
      <div className="flex-1 min-h-0 relative">
        <div className={tab === 'paint' ? 'absolute inset-0' : 'hidden'}><PaintView active={tab === 'paint'} onStitch={() => setTab('stitch')} /></div>
        <div className={tab === 'stitch' ? 'absolute inset-0' : 'hidden'}><StitchView active={tab === 'stitch'} onOpened={() => setTab('paint')} /></div>
      </div>
    </div>
  )
}

function TabBtn({ on, onClick, icon, label }: { on: boolean; onClick: () => void; icon: React.ReactNode; label: string }) {
  return (
    <button onClick={onClick} aria-pressed={on} className={`flex items-center gap-1.5 px-3 py-1.5 rounded-md text-sm transition-colors ${on ? 'bg-wb-mauve/15 text-wb-mauve' : 'text-wb-subtext0 hover:text-wb-text hover:bg-wb-surface0'}`}>
      {icon}{label}
    </button>
  )
}
