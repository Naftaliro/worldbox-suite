import { Save } from 'lucide-react'
import PageHeader from '../components/PageHeader'
import ComingSoon from '../components/ComingSoon'

export default function SaveSlots() {
  return (
    <div className="page">
      <PageHeader title="Save Slots" subtitle="Everything in WorldBox's 30 save slots." />
      <ComingSoon
        icon={<Save size={20} />}
        title="Save-slot editor"
        points={[
          'Previews of every slot, with world name, age and population',
          'Copy, move, rename and back up slots',
          'Edit kingdoms, cities, wars and world laws',
          'A snapshot before every change, so anything can be rolled back',
        ]}
      />
    </div>
  )
}
