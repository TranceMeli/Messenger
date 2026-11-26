import { describe, expect, it } from 'vitest'
import { formatAgo, parseUtc } from './time'

describe('parseUtc', () => {
  it('reads times without suffix as UTC', () => {
    expect(parseUtc('2026-11-25T10:00:00').toISOString()).toBe('2026-11-25T10:00:00.000Z')
  })

  it('keeps explicit offsets', () => {
    expect(parseUtc('2026-11-25T10:00:00Z').toISOString()).toBe('2026-11-25T10:00:00.000Z')
    expect(parseUtc('2026-11-25T12:00:00+02:00').toISOString()).toBe('2026-11-25T10:00:00.000Z')
  })
})

describe('formatAgo', () => {
  const now = new Date('2026-11-25T12:00:00Z')

  it.each([
    ['2026-11-25T11:59:40', 'gerade eben'],
    ['2026-11-25T11:57:00', 'vor 3 Min.'],
    ['2026-11-25T09:00:00', 'vor 3 Std.'],
    ['2026-11-24T10:00:00', 'vor 1 Tag'],
    ['2026-11-20T12:00:00', 'vor 5 Tagen'],
  ])('describes %s as %s', (iso, expected) => {
    expect(formatAgo(iso, now)).toBe(expected)
  })

  it('never shows negative durations for clock differences', () => {
    expect(formatAgo('2026-11-25T12:00:30', now)).toBe('gerade eben')
  })
})
