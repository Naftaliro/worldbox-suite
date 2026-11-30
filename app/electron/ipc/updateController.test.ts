import { describe, it, expect, vi } from 'vitest'
import { UpdateController, type UpdaterDeps, type PreparedUpdate } from './updateController'
import type { GithubRelease, InstallContext, UpdaterState } from './updateCore'

const release: GithubRelease = {
  tag_name: 'v1.2.0',
  html_url: 'https://github.com/Naftaliro/worldbox-suite/releases/tag/v1.2.0',
  assets: [
    { name: 'WorldBox-Studio-Setup-1.2.0.exe', browser_download_url: 'https://github.com/Naftaliro/worldbox-suite/releases/download/v1.2.0/WorldBox-Studio-Setup-1.2.0.exe', size: 1 },
    { name: 'WorldBox-Studio-1.2.0-win.zip', browser_download_url: 'https://github.com/Naftaliro/worldbox-suite/releases/download/v1.2.0/WorldBox-Studio-1.2.0-win.zip', size: 1 },
  ],
}

function make(over: Partial<UpdaterDeps> & { ctx?: Partial<InstallContext> } = {}) {
  const states: UpdaterState[] = []
  const applied: boolean[] = []
  const prepared: PreparedUpdate = { apply: async (relaunch) => { applied.push(relaunch) } }
  const deps: UpdaterDeps = {
    currentVersion: () => '1.1.0',
    context: () => ({ platform: 'win32', arch: 'x64', installedWithSetup: true, ...over.ctx }),
    fetchLatest: async () => release,
    autoUpdate: () => true,
    prepare: vi.fn(async (_plan, progress) => { progress('Downloading the update...', 50); return prepared }),
    emit: (s) => states.push(s),
    ...over,
  }
  return { c: new UpdateController(deps), deps, states, applied }
}

describe('UpdateController', () => {
  it('installed Windows copy with auto-update on: downloads by itself and waits, ready', async () => {
    const { c, states, deps } = make()
    const end = await c.check(false)
    expect(end.phase).toBe('ready')
    expect(deps.prepare).toHaveBeenCalledOnce()
    expect(states.map(s => s.phase)).toEqual(['checking', 'available', 'downloading', 'downloading', 'ready'])
    expect(states[3]).toMatchObject({ pct: 50 })
    expect(c.ready).toBe(true)
  })

  it('closing the app puts a ready update in without restarting it; Restart restarts', async () => {
    const quit = make()
    await quit.c.check(false)
    expect(await quit.c.applyOnQuit()).toBe(true)
    expect(quit.applied).toEqual([false])
    // only once
    expect(await quit.c.applyOnQuit()).toBe(false)

    const restart = make()
    await restart.c.check(false)
    expect(await restart.c.applyNow()).toEqual({ success: true })
    expect(restart.applied).toEqual([true])
  })

  it('with auto-update off it only says an update is there', async () => {
    const { c, deps } = make({ autoUpdate: () => false })
    expect((await c.check(false)).phase).toBe('available')
    expect(deps.prepare).not.toHaveBeenCalled()
    expect((await c.download()).phase).toBe('ready')
  })

  it('the portable zip only gets told, even with auto-update on', async () => {
    const { c, deps } = make({ ctx: { installedWithSetup: false } })
    const s = await c.check(false)
    expect(s).toMatchObject({ phase: 'available', plan: { method: 'manual' } })
    expect((await c.download()).phase).toBe('available')
    expect(deps.prepare).not.toHaveBeenCalled()
  })

  it('macOS only gets told, download does nothing', async () => {
    const { c, deps } = make({ ctx: { platform: 'darwin', installedWithSetup: false } })
    expect((await c.check(false)).plan?.method).toBe('manual')
    expect((await c.download()).phase).toBe('available')
    expect(deps.prepare).not.toHaveBeenCalled()
  })

  it('a failed check is quiet unless asked for', async () => {
    const offline = { fetchLatest: async () => { throw new Error('offline') } }
    expect((await make(offline).c.check(false)).phase).toBe('idle')
    expect(await make(offline).c.check(true)).toMatchObject({ phase: 'error', message: expect.stringMatching(/offline/) })
  })

  it('up to date is only said when asked', async () => {
    const same = { currentVersion: () => '1.2.0' }
    expect((await make(same).c.check(false)).phase).toBe('idle')
    expect((await make(same).c.check(true)).phase).toBe('uptodate')
  })

  it("a download that fails its check leaves nothing to apply", async () => {
    const { c } = make({ prepare: async () => { throw new Error("isn't signed by Mitchell Berg") } })
    expect(await c.check(false)).toMatchObject({ phase: 'error', message: expect.stringMatching(/signed/) })
    expect(c.ready).toBe(false)
    expect(await c.applyOnQuit()).toBe(false)
    expect((await c.applyNow()).success).toBe(false)
  })

  it('one check and one download at a time, and a ready update is not replaced by a new check', async () => {
    const { c, deps } = make()
    const [a, b] = await Promise.all([c.check(false), c.check(false)])
    expect(a).toBe(b)
    expect(deps.prepare).toHaveBeenCalledOnce()
    expect((await c.check(true)).phase).toBe('ready')
  })

  it('an apply that fails shows the error', async () => {
    const { c } = make({ prepare: async () => ({ apply: async () => { throw new Error('changed after it was checked') } }) })
    await c.check(false)
    expect(await c.applyNow()).toEqual({ success: false, message: expect.stringMatching(/changed after/) })
    expect(c.state.phase).toBe('error')
  })
})
