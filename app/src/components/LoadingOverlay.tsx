import { Loader2 } from 'lucide-react'
import { useAppStore } from '../store/useAppStore'

export default function LoadingOverlay() {
  const { isLoading, loadingMessage } = useAppStore()
  if (!isLoading) return null
  return (
    <div className="fixed inset-0 bg-wb-crust/70 backdrop-blur-sm flex items-center justify-center z-50" role="status" aria-live="polite">
      <div className="bg-wb-base border border-wb-surface1 rounded-xl p-8 flex flex-col items-center gap-4 max-w-sm w-full mx-4">
        <Loader2 size={40} className="text-wb-mauve animate-spin" />
        <p className="text-wb-text font-medium text-center">{loadingMessage || 'Loading...'}</p>
      </div>
    </div>
  )
}
