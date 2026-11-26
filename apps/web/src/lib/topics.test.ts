import { describe, expect, it } from 'vitest'
import { topics, topicStyle } from './topics'

/** Kontrastverhältnis nach WCAG 2.x. */
function luminance(hex: string): number {
  const channels = [1, 3, 5].map((i) => {
    const value = parseInt(hex.slice(i, i + 2), 16) / 255
    return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * channels[0]! + 0.7152 * channels[1]! + 0.0722 * channels[2]!
}

function contrast(a: string, b: string): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (light! + 0.05) / (dark! + 0.05)
}

describe('topic colors', () => {
  it('knows all eight topics of the design system', () => {
    expect(Object.keys(topics)).toHaveLength(8)
  })

  it.each(Object.entries(topics))(
    '%s: lettering has at least 3:1 contrast (large text)',
    (_, style) => {
      // Das Gruppenbild zeigt Initialen in großer, fetter Schrift. Dafür verlangt WCAG 3:1.
      expect(contrast(style.background, style.foreground)).toBeGreaterThanOrEqual(3)
    },
  )

  it('falls back to the general topic for unknown values', () => {
    expect(topicStyle('Unbekannt')).toEqual(topics.General)
  })
})
