import { beforeEach, describe, expect, it } from 'vitest'
import { getDeviceIdentifier, getDeviceName } from './device'

describe('device identifier', () => {
  beforeEach(() => localStorage.clear())

  it('creates a UUID once and then reuses it', () => {
    const first = getDeviceIdentifier()
    expect(first).toMatch(/^[0-9a-f-]{36}$/)
    expect(getDeviceIdentifier()).toBe(first)
  })
})

describe('device name', () => {
  it.each([
    [
      'Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:130.0) Gecko/20100101 Firefox/130.0',
      'Firefox auf Windows',
    ],
    [
      'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/130.0 Safari/537.36 Edg/130.0',
      'Edge auf Windows',
    ],
    [
      'Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 Version/17.0 Safari/605.1.15',
      'Safari auf macOS',
    ],
    ['komischer-client', 'Browser'],
  ])('describes %j', (ua, expected) => {
    expect(getDeviceName(ua)).toBe(expected)
  })
})
