// The updater's moves, with everything that touches the network, the disk or Electron passed
// in, so the tests can walk through them. updater.ts wires in the real pieces.
//
//   check()  -> idle / uptodate / available / error
//   available + automatic (installed Windows copy, AppImage) + auto-update on -> download()
//   download() -> downloading -> ready (checked, waiting) or error
//   ready: "Restart to update" -> applyNow(); closing the app -> applyOnQuit()

import { planUpdate, type GithubRelease, type InstallContext, type UpdatePlan, type UpdaterState } from './updateCore'

// A downloaded, checked update, ready to go in
export interface PreparedUpdate {
  // put it in place. relaunch: start the new version after (the Restart button), or not (on quit)
  apply(relaunch: boolean): Promise<void>
}

export interface UpdaterDeps {
  currentVersion(): string
  context(): InstallContext
  fetchLatest(): Promise<GithubRelease>
  autoUpdate(): boolean
  // download and check the plan's file; throws with a message the user can read
  prepare(plan: UpdatePlan, progress: (stage: string, pct: number) => void): Promise<PreparedUpdate>
  emit(state: UpdaterState): void
}

// methods that update without the user doing anything (when auto-update is on)
export const AUTOMATIC = new Set(['win-setup', 'appimage'])

export class UpdateController {
  state: UpdaterState = { phase: 'idle' }
  private prepared: PreparedUpdate | null = null
  private checking: Promise<UpdaterState> | null = null
  private downloading: Promise<UpdaterState> | null = null

  constructor(private deps: UpdaterDeps) {}

  private set(next: UpdaterState) {
    this.state = next
    this.deps.emit(next)
  }

  check(manual = false): Promise<UpdaterState> {
    // a download that's going or done stays as it is, a newer release can wait
    if (this.state.phase === 'downloading' || this.state.phase === 'ready') return Promise.resolve(this.state)
    if (this.checking) return this.checking
    this.checking = this.runCheck(manual).finally(() => { this.checking = null })
    return this.checking
  }

  private async runCheck(manual: boolean): Promise<UpdaterState> {
    this.set({ phase: 'checking', manual })
    let plan: UpdatePlan
    try {
      plan = planUpdate(await this.deps.fetchLatest(), this.deps.currentVersion(), this.deps.context())
    } catch (err) {
      // a check nobody asked for fails quietly (offline, GitHub busy)
      this.set(manual ? { phase: 'error', manual, message: `Couldn't check for updates: ${(err as Error).message}` } : { phase: 'idle' })
      return this.state
    }
    if (!plan.available) {
      this.set(manual ? { phase: 'uptodate', manual, plan } : { phase: 'idle', plan })
      return this.state
    }
    this.set({ phase: 'available', manual, plan })
    if (AUTOMATIC.has(plan.method) && this.deps.autoUpdate()) return this.download()
    return this.state
  }

  download(): Promise<UpdaterState> {
    if (this.downloading) return this.downloading
    const plan = this.state.plan
    if (this.state.phase !== 'available' || !plan?.available || plan.method === 'manual') return Promise.resolve(this.state)
    this.downloading = this.runDownload(plan).finally(() => { this.downloading = null })
    return this.downloading
  }

  private async runDownload(plan: UpdatePlan): Promise<UpdaterState> {
    const manual = this.state.manual
    this.set({ phase: 'downloading', plan, manual, pct: 0, stage: 'Downloading the update...' })
    try {
      this.prepared = await this.deps.prepare(plan, (stage, pct) => this.set({ phase: 'downloading', plan, manual, pct, stage }))
      this.set({ phase: 'ready', plan, manual })
    } catch (err) {
      this.prepared = null
      this.set({ phase: 'error', plan, manual, message: (err as Error).message })
    }
    return this.state
  }

  get ready(): boolean {
    return this.state.phase === 'ready' && !!this.prepared
  }

  // "Restart to update"
  async applyNow(): Promise<{ success: boolean; message?: string }> {
    if (!this.ready) return { success: false, message: 'No update is ready yet.' }
    return this.apply(true)
  }

  // the app is closing: a ready update goes in now, without starting the app again
  async applyOnQuit(): Promise<boolean> {
    if (!this.ready) return false
    return (await this.apply(false)).success
  }

  private async apply(relaunch: boolean): Promise<{ success: boolean; message?: string }> {
    const prepared = this.prepared!
    this.prepared = null
    try {
      await prepared.apply(relaunch)
      return { success: true }
    } catch (err) {
      const message = `The update couldn't be put in place: ${(err as Error).message}`
      this.set({ phase: 'error', plan: this.state.plan, message })
      return { success: false, message }
    }
  }
}
