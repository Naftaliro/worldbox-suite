// Where a redirect goes, only ever https (GitHub sends release downloads on to its file
// servers). null for anything else: an update never comes over plain http, not even halfway
export function redirectTarget(from: string, location: string): string | null {
  try {
    const next = new URL(location, from)
    return next.protocol === 'https:' ? next.href : null
  } catch {
    return null
  }
}
