import { afterEach, describe, expect, it } from 'vitest'
import { createTranslator, detectLocale, locale, setLocale, STORAGE_KEY } from './index'

const t = createTranslator({
  de: { hello: 'Hallo {name}', days: 'vor {count} Tag|vor {count} Tagen', onlyDe: 'nur deutsch' },
  en: { hello: 'Hello {name}', days: '{count} day ago|{count} days ago', onlyDe: 'only german' },
})

afterEach(() => {
  setLocale('de', { persist: false })
  localStorage.clear()
})

describe('createTranslator', () => {
  it('fuellt Platzhalter in der gewaehlten Sprache', () => {
    expect(t('hello', { name: 'Mia' })).toBe('Hallo Mia')
    setLocale('en', { persist: false })
    expect(t('hello', { name: 'Mia' })).toBe('Hello Mia')
  })

  it('waehlt die Pluralform nach Sprache', () => {
    expect(t.plural('days', 1)).toBe('vor 1 Tag')
    expect(t.plural('days', 3)).toBe('vor 3 Tagen')
    setLocale('en', { persist: false })
    expect(t.plural('days', 1)).toBe('1 day ago')
    expect(t.plural('days', 0)).toBe('0 days ago')
  })

  it('laesst unbekannte Platzhalter stehen', () => {
    expect(t('hello')).toBe('Hallo {name}')
  })
})

describe('setLocale und detectLocale', () => {
  it('setzt html lang, merkt die Wahl und stellt sie wieder her', () => {
    setLocale('en')
    expect(document.documentElement.lang).toBe('en')
    expect(localStorage.getItem(STORAGE_KEY)).toBe('en')
    expect(detectLocale()).toBe('en')
    expect(locale.value).toBe('en')
  })

  it('nimmt ohne gemerkte Wahl die Browsersprache, sonst Englisch', () => {
    const languages = vi_languages(['de-AT', 'fr'])
    expect(detectLocale()).toBe('de')
    languages(['fr-FR'])
    expect(detectLocale()).toBe('en')
  })

  it('ignoriert ungueltige gemerkte Werte', () => {
    localStorage.setItem(STORAGE_KEY, 'klingonisch')
    vi_languages(['de'])
    expect(detectLocale()).toBe('de')
  })
})

function vi_languages(value: string[]) {
  const set = (v: string[]) =>
    Object.defineProperty(navigator, 'languages', { value: v, configurable: true })
  set(value)
  return set
}
