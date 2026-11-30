// Small https-only GET helpers for the mods side (NeoModLoader's GitHub release and its dll).
// Redirects are followed only to https (GitHub hands downloads on to its file servers), and
// every response has a size cap so a wrong link can't fill memory.

import https from 'https'
import { app } from 'electron'
import { redirectTarget } from './httpsOnly'

const MAX_REDIRECTS = 5

function userAgent(): string {
  return `WorldBoxStudio/${app.getVersion()}`
}

export function httpsGetBuffer(url: string, opts: { accept?: string; maxBytes: number; timeoutMs?: number }, redirects = 0): Promise<Buffer> {
  return new Promise((resolve, reject) => {
    if (!url.startsWith('https://')) return reject(new Error('Only https downloads are allowed'))
    const req = https.get(url, { headers: { 'User-Agent': userAgent(), ...(opts.accept ? { Accept: opts.accept } : {}) } }, (res) => {
      const status = res.statusCode ?? 0
      if (status >= 300 && status < 400 && res.headers.location) {
        res.resume()
        if (redirects >= MAX_REDIRECTS) return reject(new Error('Too many redirects'))
        const next = redirectTarget(url, res.headers.location)
        if (!next) return reject(new Error('The download was sent somewhere other than https'))
        return httpsGetBuffer(next, opts, redirects + 1).then(resolve, reject)
      }
      if (status !== 200) {
        res.resume()
        return reject(new Error(status === 403 || status === 429 ? 'GitHub is limiting requests right now. Try again in a few minutes.' : `GitHub answered ${status}`))
      }
      const chunks: Buffer[] = []
      let size = 0
      res.on('data', (c: Buffer) => {
        size += c.length
        if (size > opts.maxBytes) {
          req.destroy(new Error('The download is bigger than expected'))
          return
        }
        chunks.push(c)
      })
      res.on('end', () => resolve(Buffer.concat(chunks)))
      res.on('error', reject)
    })
    req.setTimeout(opts.timeoutMs ?? 30000, () => req.destroy(new Error('The connection timed out')))
    req.on('error', reject)
  })
}

export async function httpsGetJson(url: string): Promise<unknown> {
  const buf = await httpsGetBuffer(url, { accept: 'application/vnd.github+json', maxBytes: 2 * 1024 * 1024, timeoutMs: 15000 })
  return JSON.parse(buf.toString('utf8'))
}
