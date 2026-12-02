/**
 * Asking the home router to forward the co-op port (UPnP IGD), only when the host turns on
 * "Let friends join over the internet". Finds the router with SSDP on the local network, then
 * uses its WANIPConnection (or WANPPPConnection) service: AddPortMapping, GetExternalIPAddress,
 * DeletePortMapping. It only ever talks to addresses on the home network.
 */
import dgram from 'dgram'
import http from 'http'
import type { PortOpener } from './coopHost'

const SSDP = { host: '239.255.255.250', port: 1900 }
const SERVICES = [
  'urn:schemas-upnp-org:service:WANIPConnection:2',
  'urn:schemas-upnp-org:service:WANIPConnection:1',
  'urn:schemas-upnp-org:service:WANPPPConnection:1',
]
const DESCRIPTION = 'WorldBox Studio co-op'

export function isPrivateIPv4(host: string): boolean {
  const p = host.split('.').map(Number)
  if (p.length !== 4 || p.some(n => !Number.isInteger(n) || n < 0 || n > 255)) return false
  return p[0] === 10 || (p[0] === 192 && p[1] === 168) || (p[0] === 172 && p[1] >= 16 && p[1] <= 31)
}

/** LOCATION headers of routers answering an SSDP search, within `ms`. */
export function discover(ms = 2500): Promise<string[]> {
  return new Promise(resolve => {
    const found = new Set<string>()
    const sock = dgram.createSocket({ type: 'udp4', reuseAddr: true })
    const done = () => { try { sock.close() } catch { /* closed */ } resolve([...found]) }
    sock.on('message', msg => {
      const m = /^location:\s*(\S+)/im.exec(msg.toString())
      if (!m) return
      try { if (isPrivateIPv4(new URL(m[1]).hostname)) found.add(m[1]) } catch { /* bad url */ }
    })
    sock.on('error', done)
    sock.bind(0, () => {
      for (const st of ['urn:schemas-upnp-org:device:InternetGatewayDevice:1', ...SERVICES]) {
        const req = `M-SEARCH * HTTP/1.1\r\nHOST: ${SSDP.host}:${SSDP.port}\r\nMAN: "ssdp:discover"\r\nMX: 2\r\nST: ${st}\r\n\r\n`
        sock.send(req, SSDP.port, SSDP.host)
      }
    })
    setTimeout(done, ms).unref?.()
  })
}

function request(url: string, body?: { action: string; service: string; xml: string }): Promise<{ status: number; text: string; localAddress: string }> {
  return new Promise((resolve, reject) => {
    const u = new URL(url)
    if (u.protocol !== 'http:' || !isPrivateIPv4(u.hostname)) { reject(new Error('not a home-network address')); return }
    const req = http.request({
      host: u.hostname, port: u.port || 80, path: u.pathname + u.search, method: body ? 'POST' : 'GET', timeout: 4000,
      headers: body ? { 'Content-Type': 'text/xml; charset="utf-8"', SOAPAction: `"${body.service}#${body.action}"` } : {},
    }, res => {
      const chunks: Buffer[] = []
      let size = 0
      res.on('data', (c: Buffer) => { size += c.length; if (size > 512 * 1024) req.destroy(); else chunks.push(c) })
      res.on('end', () => resolve({ status: res.statusCode ?? 0, text: Buffer.concat(chunks).toString('utf8'), localAddress: req.socket?.localAddress ?? '' }))
    })
    req.on('timeout', () => req.destroy(new Error('the router didn’t answer')))
    req.on('error', reject)
    if (body) req.write(body.xml)
    req.end()
  })
}

export interface Gateway { controlUrl: string; service: string; localAddress: string }

/** The router's port-forwarding service from its description, if it has one. */
export function parseDescription(xml: string, location: string): { controlUrl: string; service: string } | null {
  const base = /<URLBase>\s*([^<\s]+)\s*<\/URLBase>/i.exec(xml)?.[1] ?? location
  for (const svc of SERVICES) {
    const re = new RegExp(`<service>(?:(?!</service>)[\\s\\S])*?<serviceType>\\s*${svc.replace(/[.:]/g, '\\$&')}\\s*</serviceType>(?:(?!</service>)[\\s\\S])*?<controlURL>\\s*([^<\\s]+)\\s*</controlURL>`, 'i')
    const m = re.exec(xml)
    if (m) {
      try { return { controlUrl: new URL(m[1], base).href, service: svc } } catch { /* bad url */ }
    }
  }
  return null
}

export async function findGateway(): Promise<Gateway | null> {
  for (const loc of await discover()) {
    try {
      const r = await request(loc)
      const d = parseDescription(r.text, loc)
      if (d) return { ...d, localAddress: r.localAddress.replace(/^::ffff:/, '') }
    } catch { /* try the next */ }
  }
  return null
}

function soap(service: string, action: string, args: Record<string, string | number>): string {
  const inner = Object.entries(args).map(([k, v]) => `<${k}>${String(v).replace(/[<>&]/g, '')}</${k}>`).join('')
  return `<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body><u:${action} xmlns:u="${service}">${inner}</u:${action}></s:Body></s:Envelope>`
}

async function call(gw: Gateway, action: string, args: Record<string, string | number>) {
  const r = await request(gw.controlUrl, { action, service: gw.service, xml: soap(gw.service, action, args) })
  if (r.status !== 200) {
    const code = /<errorCode>(\d+)<\/errorCode>/.exec(r.text)?.[1]
    const desc = /<errorDescription>([^<]*)<\/errorDescription>/.exec(r.text)?.[1]
    throw new Error(`the router refused (${code ?? r.status}${desc ? ` ${desc}` : ''})`)
  }
  return r.text
}

/** Opens and closes the co-op port on the router; remembers the router between the two. */
export class UpnpPortOpener implements PortOpener {
  private gw: Gateway | null = null

  async open(port: number): Promise<{ externalIp: string | null }> {
    this.gw = await findGateway()
    if (!this.gw) throw new Error('No router answered. UPnP may be off on your router: use Tailscale instead, or forward the port by hand.')
    const args = (lease: number) => ({
      NewRemoteHost: '', NewExternalPort: port, NewProtocol: 'TCP', NewInternalPort: port,
      NewInternalClient: this.gw!.localAddress, NewEnabled: 1, NewPortMappingDescription: DESCRIPTION, NewLeaseDuration: lease,
    })
    // a lease ends by itself if Studio closes without cleaning up; some routers only take 0 (no end)
    try { await call(this.gw, 'AddPortMapping', args(4 * 3600)) } catch { await call(this.gw, 'AddPortMapping', args(0)) }
    let externalIp: string | null = null
    try { externalIp = /<NewExternalIPAddress>\s*([^<\s]+)\s*</i.exec(await call(this.gw, 'GetExternalIPAddress', {}))?.[1] ?? null } catch { /* unknown */ }
    // a router behind another router (carrier NAT) reports a private address: guests can't reach that
    if (externalIp && (isPrivateIPv4(externalIp) || /^100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\./.test(externalIp))) throw new Error(`Your router is behind another network (its address is ${externalIp}), so friends outside can't reach it this way. Use Tailscale instead.`)
    return { externalIp }
  }

  async close(port: number): Promise<void> {
    if (!this.gw) return
    await call(this.gw, 'DeletePortMapping', { NewRemoteHost: '', NewExternalPort: port, NewProtocol: 'TCP' }).catch(() => {})
  }
}
