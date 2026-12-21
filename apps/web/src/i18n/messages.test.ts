import { afterEach, describe, expect, it } from 'vitest'
import { setLocale } from '@weeoo/i18n'
import { messages, t, type MessageKey } from './index'

afterEach(() => setLocale('de', { persist: false }))

const placeholders = (text: string) => [...text.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort()
const keys = Object.keys(messages.de) as MessageKey[]

// Einträge, die in beiden Sprachen gleich lauten (Namen, Fachwörter, reine Platzhalter).
const SAME_IN_BOTH = new Set<string>([
  'nav.chats',
  'nav.matching',
  'title.chats',
  'title.chat',
  'title.matching',
  'topic.Gaming',
  'topic.Sport',
  'chatList.filter',
  'row.sender',
  'row.fileWithText',
  'msgMenu.moderation',
  'reactions.chip',
  'role.Admin',
  'role.Moderator',
  'pane.chatLabel',
  'search.chats',
  'settings.theme.system',
  'settings.matchingLink',
  'chats.title',
  'onboarding.optional',
  'mset.title',
  'prefs.intensity.Normal',
  'nav.moderation',
])

describe('Texte in Deutsch und Englisch', () => {
  it('hat zu jedem deutschen Schlüssel einen englischen und umgekehrt', () => {
    expect(Object.keys(messages.en).sort()).toEqual([...keys].sort())
  })

  it.each(keys)('%s: nichts ist leer', (key) => {
    expect(messages.de[key].trim()).not.toBe('')
    expect(messages.en[key].trim()).not.toBe('')
  })

  it('nutzt in beiden Sprachen dieselben Platzhalter', () => {
    const differing = keys.filter(
      (key) =>
        JSON.stringify(placeholders(messages.de[key])) !==
        JSON.stringify(placeholders(messages.en[key])),
    )
    expect(differing).toEqual([])
  })

  it('hat bei Pluralen in beiden Sprachen zwei Formen', () => {
    const plural = keys.filter((key) => messages.de[key].includes('|'))
    expect(plural.length).toBeGreaterThan(0)
    for (const key of plural) {
      expect(messages.de[key].split('|')).toHaveLength(2)
      expect(messages.en[key].split('|')).toHaveLength(2)
    }
  })

  it('übersetzt wirklich: Der englische Text ist nicht der deutsche (außer bei Ausnahmen)', () => {
    const same = keys.filter((key) => messages.de[key] === messages.en[key])
    expect(same.filter((key) => !SAME_IN_BOTH.has(key))).toEqual([])
  })

  it('wechselt mit der Sprache', () => {
    expect(t('nav.settings')).toBe('Einstellungen')
    setLocale('en', { persist: false })
    expect(t('nav.settings')).toBe('Settings')
    expect(t.plural('time.daysAgo', 2)).toBe('2 days ago')
  })
})
