import { describe, it, expect } from 'vitest'
import { redirectTarget } from './httpsOnly'

describe('redirectTarget', () => {
  it('follows https redirects, relative ones too', () => {
    expect(redirectTarget('https://github.com/a', 'https://objects.githubusercontent.com/x')).toBe('https://objects.githubusercontent.com/x')
    expect(redirectTarget('https://github.com/a/b', '/c')).toBe('https://github.com/c')
  })
  it('refuses anything that is not https', () => {
    expect(redirectTarget('https://github.com/a', 'http://evil.example/x')).toBeNull()
    expect(redirectTarget('https://github.com/a', 'file:///C:/Windows/system32/cmd.exe')).toBeNull()
    expect(redirectTarget('https://github.com/a', 'javascript:alert(1)')).toBeNull()
  })
})
