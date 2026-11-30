import { useState } from 'react'
import { ClipboardCopy, Check } from 'lucide-react'

export default function CopyDiagnosticsButton({ className = 'btn-outline' }: { className?: string }) {
  const [copied, setCopied] = useState(false)
  const copy = async () => {
    await window.electronAPI.diagnostics.copy()
    setCopied(true)
    setTimeout(() => setCopied(false), 2500)
  }
  return (
    <button onClick={copy} className={className}>
      {copied ? <Check size={14} /> : <ClipboardCopy size={14} />}
      {copied ? 'Copied' : 'Copy diagnostics'}
    </button>
  )
}
