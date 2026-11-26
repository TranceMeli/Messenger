import { describe, expect, it } from 'vitest'
import type { ChatMessageDto } from '@weeoo/models'
import {
  buildTimeline,
  firstUnread,
  formatDayLabel,
  formatListTime,
  previewOf,
  type LocalMessage,
} from './chatFormat'

const NOW = new Date(2026, 10, 26, 12, 0, 0) // Lokalzeit, damit die Tests von der Zeitzone unabhängig sind

/** ISO-Zeit in UTC für eine lokale Zeit relativ zu NOW. */
const at = (daysAgo: number, hour: number, minute = 0) =>
  new Date(2026, 10, 26 - daysAgo, hour, minute, 0).toISOString()

let seq = 0
const msg = (overrides: Partial<ChatMessageDto> = {}): ChatMessageDto => ({
  id: `m${++seq}`,
  conversationId: 'c',
  seq,
  senderId: 'u1',
  senderName: 'Anna',
  body: 'Hallo',
  createdAt: at(0, 9),
  isMine: false,
  senderBlockedByMe: false,
  clientMessageId: null,
  status: null,
  readCount: null,
  recipientCount: null,
  ...overrides,
})

describe('formatListTime', () => {
  it('shows the clock for today, “Gestern” for yesterday, the weekday this week and the date later', () => {
    expect(formatListTime(at(0, 9, 5), NOW)).toMatch(/09:05/)
    expect(formatListTime(at(1, 20), NOW)).toBe('Gestern')
    expect(formatListTime(at(3, 8), NOW)).toMatch(/^[A-Za-zÄÖÜäöü]{2,3}$/)
    expect(formatListTime(at(10, 8), NOW)).toMatch(/16\.11\.26/)
  })
})

describe('formatDayLabel', () => {
  it('names today and yesterday, otherwise the date, with the year only when it differs', () => {
    expect(formatDayLabel(at(0, 9), NOW)).toBe('Heute')
    expect(formatDayLabel(at(1, 9), NOW)).toBe('Gestern')
    expect(formatDayLabel(at(5, 9), NOW)).toBe('21. November')
    expect(formatDayLabel(new Date(2025, 2, 3, 9).toISOString(), NOW)).toBe('3. März 2025')
  })
})

describe('previewOf', () => {
  it('flattens line breaks and shortens long text with an ellipsis', () => {
    expect(previewOf('Zeile eins\n\nZeile   zwei')).toBe('Zeile eins Zeile zwei')
    const long = previewOf('x'.repeat(200), 20)
    expect(long).toHaveLength(20)
    expect(long.endsWith('…')).toBe(true)
  })
})

describe('buildTimeline', () => {
  it('inserts a day separator at the start and whenever the day changes', () => {
    const items = buildTimeline(
      [msg({ createdAt: at(1, 9) }), msg({ createdAt: at(0, 9) })],
      [],
      null,
      NOW,
    )

    expect(
      items.filter((i) => i.kind === 'day').map((i) => (i.kind === 'day' ? i.label : '')),
    ).toEqual(['Gestern', 'Heute'])
  })

  it('groups consecutive messages of the same person: name on the first, avatar on the last', () => {
    const items = buildTimeline(
      [
        msg({ createdAt: at(0, 9, 0) }),
        msg({ createdAt: at(0, 9, 1) }),
        msg({ createdAt: at(0, 9, 2) }),
      ],
      [],
      null,
      NOW,
    )

    const flags = items
      .filter((i) => i.kind === 'message')
      .map((i) => (i.kind === 'message' ? [i.showName, i.showAvatar] : []))
    expect(flags).toEqual([
      [true, false],
      [false, false],
      [false, true],
    ])
  })

  it('starts a new group for another sender or after a long pause', () => {
    const items = buildTimeline(
      [
        msg({ senderId: 'u1', createdAt: at(0, 9, 0) }),
        msg({ senderId: 'u2', senderName: 'Ben', createdAt: at(0, 9, 1) }),
        msg({ senderId: 'u2', senderName: 'Ben', createdAt: at(0, 9, 30) }),
      ],
      [],
      null,
      NOW,
    )

    const names = items
      .filter((i) => i.kind === 'message')
      .map((i) => (i.kind === 'message' ? i.showName : null))
    expect(names).toEqual([true, true, true])
  })

  it('shows no name and no avatar on own messages', () => {
    const items = buildTimeline([msg({ isMine: true, senderId: 'me' })], [], null, NOW)

    const own = items.find((i) => i.kind === 'message')
    expect(own).toMatchObject({ showName: false, showAvatar: false })
  })

  it('puts the “Neue Nachrichten” divider before the first unread message', () => {
    const read = msg({ seq: 1 })
    const unread = msg({ seq: 2 })
    const items = buildTimeline([read, unread], [], 2, NOW)

    const kinds = items.map((i) => i.kind)
    expect(kinds).toEqual(['day', 'message', 'unread', 'message'])
  })

  it('does not group a message across the unread divider', () => {
    const items = buildTimeline(
      [msg({ seq: 1, createdAt: at(0, 9, 0) }), msg({ seq: 2, createdAt: at(0, 9, 1) })],
      [],
      2,
      NOW,
    )

    const second = items.filter((i) => i.kind === 'message')[1]
    expect(second).toMatchObject({ showName: true })
  })

  it('appends unconfirmed own messages at the end', () => {
    const local: LocalMessage = {
      id: 'l1',
      body: 'Noch nicht bestätigt',
      createdAt: at(0, 10),
      state: 'pending',
    }

    const items = buildTimeline([msg()], [local], null, NOW)

    expect(items.at(-1)).toMatchObject({ kind: 'local', key: 'l1' })
  })

  it('does not group messages of blocked people with their neighbours', () => {
    const items = buildTimeline(
      [
        msg({ senderBlockedByMe: true, createdAt: at(0, 9, 0) }),
        msg({ senderBlockedByMe: true, createdAt: at(0, 9, 1) }),
      ],
      [],
      null,
      NOW,
    )

    expect(
      items.filter((i) => i.kind === 'message').every((i) => i.kind === 'message' && i.showName),
    ).toBe(true)
  })
})

describe('firstUnread', () => {
  it('finds the first message of someone else beyond the read pointer', () => {
    const a = msg({ seq: 5 })
    const mine = msg({ seq: 6, isMine: true })
    const b = msg({ seq: 7 })

    expect(firstUnread([a, mine, b], 5)).toBe(7)
    expect(firstUnread([a, mine, b], 7)).toBeNull()
    expect(firstUnread([a, b], 0)).toBe(5)
  })
})
