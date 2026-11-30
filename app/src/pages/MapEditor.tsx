import { Map } from 'lucide-react'
import PageHeader from '../components/PageHeader'
import ComingSoon from '../components/ComingSoon'

export default function MapEditor() {
  return (
    <div className="page">
      <PageHeader title="Map Editor" subtitle="Paint and stitch worlds, then send them straight to a save slot." />
      <ComingSoon
        icon={<Map size={20} />}
        title="Map editor"
        points={[
          'Paint terrain with brushes and fill, with undo',
          'Stitch two or more worlds into one, with archipelagos between them',
          'Start from continent, pangaea, archipelago and atoll templates',
          'Export straight into a WorldBox save slot with its preview',
        ]}
      />
    </div>
  )
}
