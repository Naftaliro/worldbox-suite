import { describe, expect, it } from 'vitest'
import { issueLink, reportVersion, MAX_ISSUE_URL } from './reportIssue'

describe('issueLink', () => {
  it('prefills the issue form with the report and version', () => {
    const r = issueLink('WorldBox Studio diagnostic report\nApp: 1.0.0\nMods:\n  ok SuiteHub', { title: 'Game froze', version: '1.0.0' })
    expect(r.trimmed).toBe(false)
    const u = new URL(r.url)
    expect(u.origin + u.pathname).toBe('https://github.com/Naftaliro/worldbox-suite/issues/new')
    expect(u.searchParams.get('template')).toBe('bug_report.yml')
    expect(u.searchParams.get('title')).toBe('[Problem] Game froze')
    expect(u.searchParams.get('version')).toBe('1.0.0')
    expect(u.searchParams.get('report')).toContain('ok SuiteHub')
  })

  it('cuts a long report to fit, at a line break, and says so', () => {
    const report = Array.from({ length: 2000 }, (_, i) => `line ${i}: something in the log ${'x'.repeat(20)}`).join('\n')
    const r = issueLink(report)
    expect(r.trimmed).toBe(true)
    expect(r.url.length).toBeLessThanOrEqual(MAX_ISSUE_URL)
    const body = new URL(r.url).searchParams.get('report')!
    expect(body).toMatch(/cut short/)
    expect(body.startsWith('line 0:')).toBe(true)
  })

  it('reads the app version from a report', () => {
    expect(reportVersion('Report\nApp: 0.1.0\nGame: 0.51.2')).toBe('0.1.0')
    expect(reportVersion('nothing')).toBeUndefined()
  })
})
