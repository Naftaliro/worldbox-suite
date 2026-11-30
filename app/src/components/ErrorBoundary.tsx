import { Component } from 'react'
import type { ReactNode } from 'react'
import { AlertTriangle, RotateCcw } from 'lucide-react'
import CopyDiagnosticsButton from './CopyDiagnosticsButton'

// If a page crashes, show what happened instead of a blank window
export default class ErrorBoundary extends Component<{ children: ReactNode }, { error: Error | null }> {
  state = { error: null as Error | null }

  static getDerivedStateFromError(error: Error) {
    return { error }
  }

  componentDidCatch(error: Error) {
    window.electronAPI.diagnostics.reportError('page', `${error.message}\n${error.stack || ''}`)
  }

  render() {
    const { error } = this.state
    if (!error) return this.props.children
    return (
      <div className="h-full flex items-center justify-center p-8">
        <div className="card p-6 max-w-lg w-full space-y-4">
          <div className="flex items-center gap-3">
            <AlertTriangle size={22} className="text-wb-red" />
            <h2 className="text-lg font-semibold text-wb-text">Something broke on this page</h2>
          </div>
          <p className="text-sm text-wb-subtext0">Your worlds and mods are fine. Reloading usually fixes it. If it keeps happening, copy the diagnostics and paste them in a bug report.</p>
          <pre className="text-xs text-wb-overlay1 bg-wb-crust rounded-md p-3 overflow-auto max-h-40 selectable">{error.message}</pre>
          <div className="flex gap-2">
            <button onClick={() => location.reload()} className="btn-primary"><RotateCcw size={14} /> Reload</button>
            <CopyDiagnosticsButton className="btn-outline" />
          </div>
        </div>
      </div>
    )
  }
}
