import { Activity } from 'lucide-react'
import PageHeader from '../components/PageHeader'
import ComingSoon from '../components/ComingSoon'
import CopyDiagnosticsButton from '../components/CopyDiagnosticsButton'

export default function Diagnostics() {
  return (
    <div className="page">
      <PageHeader title="Diagnostics" subtitle="What went wrong, in plain words." actions={<CopyDiagnosticsButton />} />
      <ComingSoon
        icon={<Activity size={20} />}
        title="Mod health"
        points={[
          "Reads WorldBox's Player.log as the game runs",
          'A green or red badge for every mod, with its compile errors or crash',
          'One button to copy a report for a bug report',
        ]}
      />
    </div>
  )
}
