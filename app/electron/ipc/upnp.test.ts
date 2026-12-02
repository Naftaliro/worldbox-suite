import { describe, it, expect } from 'vitest'
import { isPrivateIPv4, parseDescription } from './upnp'

describe('upnp', () => {
  it('only home-network addresses count as private', () => {
    expect(isPrivateIPv4('192.168.1.1')).toBe(true)
    expect(isPrivateIPv4('10.0.0.138')).toBe(true)
    expect(isPrivateIPv4('172.20.1.1')).toBe(true)
    expect(isPrivateIPv4('172.32.1.1')).toBe(false)
    expect(isPrivateIPv4('8.8.8.8')).toBe(false)
    expect(isPrivateIPv4('example.com')).toBe(false)
  })

  it('finds the port-forwarding service in a router description', () => {
    const xml = `<root><URLBase>http://192.168.1.1:5000/</URLBase><device><serviceList>
      <service><serviceType>urn:schemas-upnp-org:service:Layer3Forwarding:1</serviceType><controlURL>/l3f</controlURL></service>
      <service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><SCPDURL>/x.xml</SCPDURL><controlURL>/ctl/IPConn</controlURL></service>
      </serviceList></device></root>`
    expect(parseDescription(xml, 'http://192.168.1.1:5000/rootDesc.xml')).toEqual({
      controlUrl: 'http://192.168.1.1:5000/ctl/IPConn', service: 'urn:schemas-upnp-org:service:WANIPConnection:1',
    })
    expect(parseDescription('<root></root>', 'http://192.168.1.1/')).toBeNull()
  })
})
