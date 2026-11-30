import { describe, it, expect } from 'vitest'
import { deflateSync, inflateSync } from 'zlib'

describe('toolchain', () => {
  it('runs vitest with node zlib', () => {
    expect(inflateSync(deflateSync(Buffer.from('{}'))).toString()).toBe('{}')
  })
})
