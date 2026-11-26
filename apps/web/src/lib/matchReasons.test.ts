import { describe, expect, it } from 'vitest'
import { describeReason, describeReasons, joinList } from './matchReasons'

describe('joinList', () => {
  it.each([
    [[], ''],
    [['A'], 'A'],
    [['A', 'B'], 'A und B'],
    [['A', 'B', 'C'], 'A, B und C'],
  ])('joins %j as %j', (items, expected) => {
    expect(joinList(items)).toBe(expected)
  })
})

describe('describeReason', () => {
  it('explains shared interests the way the product concept words it', () => {
    expect(describeReason({ code: 'shared_interests', items: ['Gaming', 'Zeichnen'] })).toBe(
      'Ihr interessiert euch für Gaming und Zeichnen.',
    )
  })

  it('explains shared goals', () => {
    expect(describeReason({ code: 'shared_goals', items: ['Gemeinsame Projekte'] })).toBe(
      'Ihr habt ähnliche Ziele: Gemeinsame Projekte.',
    )
  })

  it('translates activity times', () => {
    expect(describeReason({ code: 'similar_activity_times', items: ['Evening', 'Weekend'] })).toBe(
      'Ihr seid zu ähnlichen Zeiten aktiv: abends und am Wochenende.',
    )
  })

  it('describes the group size with and without a known size', () => {
    expect(describeReason({ code: 'group_size_fit', items: ['Small'] })).toBe(
      'Die Gruppe ist klein, so wie du es dir wünschst.',
    )
    expect(describeReason({ code: 'group_size_fit', items: [] })).toBe(
      'Die Gruppengröße passt zu deinem Wunsch.',
    )
  })

  it('explains complementary and discovery matches', () => {
    expect(describeReason({ code: 'complementary_interests', items: ['Programmierung'] })).toBe(
      'Du bringst Neues mit: Programmierung.',
    )
    expect(describeReason({ code: 'new_perspectives', items: ['Musik', 'Fotografie'] })).toBe(
      'Hier entdeckst du Neues: Musik und Fotografie.',
    )
  })

  it('ignores codes it does not know', () => {
    expect(describeReason({ code: 'something_new', items: ['x'] })).toBeNull()
  })
})

describe('describeReasons', () => {
  it('keeps the order and drops unknown codes', () => {
    const texts = describeReasons([
      { code: 'shared_interests', items: ['Gaming'] },
      { code: 'unknown', items: [] },
      { code: 'shared_goals', items: ['Lernen und Wissensaustausch'] },
    ])

    expect(texts).toEqual([
      'Ihr interessiert euch für Gaming.',
      'Ihr habt ähnliche Ziele: Lernen und Wissensaustausch.',
    ])
  })
})
