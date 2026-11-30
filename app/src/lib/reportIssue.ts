// "Report a problem": a prefilled GitHub issue for the suite's repo, built from the (already
// sanitized) diagnostic report. Browsers and GitHub choke on very long links, so the report is
// trimmed to fit; when it was, the page copies the whole report for the user to paste instead.

export const ISSUE_REPO = 'Naftaliro/worldbox-suite'
/** Keep the whole link under this (GitHub starts refusing somewhere past 8 KB) */
export const MAX_ISSUE_URL = 7000

export interface IssueLink {
  url: string
  /** the report didn't fit and was cut short */
  trimmed: boolean
}

const TRIM_NOTE = '\n... (cut short: paste the full report from your clipboard here)'

export function issueLink(report: string, opts: { title?: string; version?: string } = {}): IssueLink {
  const base = `https://github.com/${ISSUE_REPO}/issues/new`
  const params = (body: string) => {
    const q = new URLSearchParams({ template: 'bug_report.yml', title: `[Problem] ${opts.title ?? ''}`.trimEnd() })
    if (opts.version) q.set('version', opts.version)
    q.set('report', body)
    return `${base}?${q.toString()}`
  }
  const full = params(report)
  if (full.length <= MAX_ISSUE_URL) return { url: full, trimmed: false }
  // binary search the longest prefix (by lines where possible) that fits with the note
  let lo = 0
  let hi = report.length
  while (lo < hi) {
    const mid = Math.ceil((lo + hi) / 2)
    if (params(report.slice(0, mid) + TRIM_NOTE).length <= MAX_ISSUE_URL) lo = mid
    else hi = mid - 1
  }
  let cut = report.slice(0, lo)
  const nl = cut.lastIndexOf('\n')
  if (nl > lo * 0.6) cut = cut.slice(0, nl)
  return { url: params(cut + TRIM_NOTE), trimmed: true }
}

/** "App: 1.2.3" line of the report, if any */
export function reportVersion(report: string): string | undefined {
  return /^App:\s*(\S+)/m.exec(report)?.[1]
}
