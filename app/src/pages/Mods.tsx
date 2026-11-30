import { Puzzle } from 'lucide-react'
import PageHeader from '../components/PageHeader'
import ComingSoon from '../components/ComingSoon'

export default function Mods() {
  return (
    <div className="page">
      <PageHeader title="Mods" subtitle="Turn mods on and off and keep them up to date. Changes apply the next time WorldBox starts." />
      <ComingSoon
        icon={<Puzzle size={20} />}
        title="Mod manager"
        points={[
          'Install or update NeoModLoader in one click',
          'The WorldBox Suite pack and the opt-in ModernAge expansion, kept up to date with the app',
          'Your other NeoModLoader mods, on or off',
          'Classic and Modern profiles, and a profile per world',
          "Each mod's settings without editing JSON",
        ]}
      />
    </div>
  )
}
