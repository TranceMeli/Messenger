/**
 * Die gemeinsame Sprachgrundlage von WeeOo: Welche Sprache gilt, und wie wird aus einem Schlüssel ein Text.
 *
 * - Jede App und jedes Paket führt seine Texte selbst und legt sie mit `createTranslator` an. Die gewählte Sprache
 *   (`locale`) ist dabei für alle dieselbe und reaktiv: Wechselt sie, zeichnen sich alle Texte in Vorlagen neu.
 * - Die Texte liegen als flache Schlüssel-Text-Paare vor. Die englische Fassung muss genau dieselben Schlüssel
 *   haben wie die deutsche, das prüft TypeScript.
 */
import { shallowRef } from 'vue'

export type Locale = 'de' | 'en'

export const LOCALES: readonly { value: Locale; label: string }[] = [
  { value: 'de', label: 'Deutsch' },
  { value: 'en', label: 'English' },
]

export const DEFAULT_LOCALE: Locale = 'de'
export const STORAGE_KEY = 'weeoo.locale'

export function isLocale(value: unknown): value is Locale {
  return value === 'de' || value === 'en'
}

/** Die aktuelle Sprache. Bis die App `detectLocale` aufruft, ist es Deutsch (so laufen auch die Tests). */
export const locale = shallowRef<Locale>(DEFAULT_LOCALE)

/** Wählt die Sprache für die gesamte Oberfläche. Merkt sie sich und setzt `<html lang>`. */
export function setLocale(next: Locale, options: { persist?: boolean } = {}): void {
  locale.value = next
  if (typeof document !== 'undefined') document.documentElement.lang = next
  if (options.persist !== false) {
    try {
      localStorage.setItem(STORAGE_KEY, next)
    } catch {
      // Speicher gesperrt (privater Modus): Die Sprache gilt dann nur für diese Sitzung.
    }
  }
}

/**
 * Bestimmt die Startsprache: zuerst die gemerkte Wahl, sonst die Sprache des Browsers (Deutsch oder Englisch),
 * sonst Englisch als internationale Vorgabe.
 */
export function detectLocale(): Locale {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    if (isLocale(saved)) return saved
  } catch {
    // siehe oben
  }
  const languages =
    typeof navigator === 'undefined' ? [] : (navigator.languages ?? [navigator.language])
  for (const language of languages) {
    const base = language.toLowerCase().split('-')[0]
    if (isLocale(base)) return base
  }
  return 'en'
}

export type Params = Record<string, string | number>

function interpolate(text: string, params?: Params): string {
  if (!params) return text
  return text.replace(/\{(\w+)\}/g, (whole, name: string) => String(params[name] ?? whole))
}

export interface Translator<K extends string> {
  /** Der Text zum Schlüssel in der aktuellen Sprache. Platzhalter wie `{name}` füllt `params`. */
  (key: K, params?: Params): string
  /**
   * Wie `t`, wählt aber nach `count` die passende Form. Die Formen stehen im Text, getrennt mit `|`, in der Reihenfolge
   * der Pluralregeln der Sprache (Deutsch und Englisch: „eins|andere“). `{count}` ist automatisch gefüllt.
   */
  plural(key: K, count: number, params?: Params): string
}

export function createTranslator<K extends string>(
  messages: Record<Locale, Record<K, string>>,
): Translator<K> {
  const t = ((key: K, params?: Params) =>
    interpolate(
      messages[locale.value][key] ?? messages[DEFAULT_LOCALE][key] ?? key,
      params,
    )) as Translator<K>

  t.plural = (key, count, params) => {
    const forms = (messages[locale.value][key] ?? messages[DEFAULT_LOCALE][key] ?? key).split('|')
    const form =
      new Intl.PluralRules(locale.value).select(count) === 'one' ? forms[0] : (forms[1] ?? forms[0])
    return interpolate(form ?? key, { count, ...params })
  }
  return t
}

const formatters = new Map<string, Intl.DateTimeFormat | Intl.NumberFormat>()

/** Ein Datumsformat in der gewählten Sprache. Gleiche Formate werden wiederverwendet. */
export function dateFormat(options: Intl.DateTimeFormatOptions): Intl.DateTimeFormat {
  const key = `d|${intlLocale()}|${JSON.stringify(options)}`
  let format = formatters.get(key)
  if (!format) formatters.set(key, (format = new Intl.DateTimeFormat(intlLocale(), options)))
  return format as Intl.DateTimeFormat
}

/** Ein Zahlenformat in der gewählten Sprache (Komma oder Punkt als Dezimalzeichen). */
export function numberFormat(options: Intl.NumberFormatOptions): Intl.NumberFormat {
  const key = `n|${intlLocale()}|${JSON.stringify(options)}`
  let format = formatters.get(key)
  if (!format) formatters.set(key, (format = new Intl.NumberFormat(intlLocale(), options)))
  return format as Intl.NumberFormat
}

/** Das Gebietsschema für `Intl` und `toLocaleString`, passend zur gewählten Sprache. */
export function intlLocale(): string {
  return locale.value === 'de' ? 'de-DE' : 'en-GB'
}
