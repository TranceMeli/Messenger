/**
 * Client-seitige Validierung. Sie spiegelt die FluentValidation-Regeln der API und dient nur der schnellen
 * Rückmeldung. Maßgeblich ist immer die serverseitige Prüfung.
 */
import { createTranslator } from '@weeoo/i18n'

const messages = {
  de: {
    'email.required': 'Bitte gib deine E-Mail-Adresse ein.',
    'email.tooLong': 'Die E-Mail-Adresse ist zu lang.',
    'email.invalid': 'Bitte gib eine gültige E-Mail-Adresse ein.',
    'password.required': 'Bitte gib ein Passwort ein.',
    'password.min': 'Das Passwort braucht mindestens {min} Zeichen.',
    'password.lower': 'Das Passwort braucht mindestens einen Kleinbuchstaben.',
    'password.upper': 'Das Passwort braucht mindestens einen Großbuchstaben.',
    'password.digit': 'Das Passwort braucht mindestens eine Ziffer.',
    'password.loginRequired': 'Bitte gib dein Passwort ein.',
    'displayName.required': 'Bitte gib einen Anzeigenamen ein.',
    'displayName.max': 'Der Anzeigename darf höchstens {max} Zeichen lang sein.',
    'bio.max': 'Die Kurzbeschreibung darf höchstens {max} Zeichen lang sein.',
    'language.invalid': 'Die Sprache muss ein Code wie „de“ oder „en-GB“ sein.',
    'timeZone.required': 'Bitte wähle eine Zeitzone.',
    'timeZone.unknown': 'Die Zeitzone ist unbekannt.',
  },
  en: {
    'email.required': 'Please enter your email address.',
    'email.tooLong': 'The email address is too long.',
    'email.invalid': 'Please enter a valid email address.',
    'password.required': 'Please enter a password.',
    'password.min': 'The password needs at least {min} characters.',
    'password.lower': 'The password needs at least one lowercase letter.',
    'password.upper': 'The password needs at least one uppercase letter.',
    'password.digit': 'The password needs at least one digit.',
    'password.loginRequired': 'Please enter your password.',
    'displayName.required': 'Please enter a display name.',
    'displayName.max': 'The display name can be at most {max} characters long.',
    'bio.max': 'The short bio can be at most {max} characters long.',
    'language.invalid': 'The language must be a code like “de” or “en-GB”.',
    'timeZone.required': 'Please choose a time zone.',
    'timeZone.unknown': 'The time zone is unknown.',
  },
} as const

const t = createTranslator<keyof (typeof messages)['de']>(messages)

export const PASSWORD_MIN_LENGTH = 10
export const DISPLAY_NAME_MAX_LENGTH = 50
export const BIO_MAX_LENGTH = 280

/** Mindestangabe im Onboarding. Muss zum Wert `MatchingPolicy.MinInterests` der API passen. */
export const MIN_INTERESTS = 3

/** Gibt eine Fehlermeldung zurück oder `null`, wenn der Wert gültig ist. */
export type Rule = (value: string) => string | null

export const email: Rule = (value) => {
  const v = value.trim()
  if (!v) return t('email.required')
  if (v.length > 254) return t('email.tooLong')
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v)) return t('email.invalid')
  return null
}

export const password: Rule = (value) => {
  if (!value) return t('password.required')
  if (value.length < PASSWORD_MIN_LENGTH) return t('password.min', { min: PASSWORD_MIN_LENGTH })
  if (!/[a-z]/.test(value)) return t('password.lower')
  if (!/[A-Z]/.test(value)) return t('password.upper')
  if (!/[0-9]/.test(value)) return t('password.digit')
  return null
}

/** Beim Login prüfen wir nur, dass etwas eingegeben wurde. Die Regeln gelten bei der Registrierung. */
export const loginPassword: Rule = (value) => (value ? null : t('password.loginRequired'))

export const displayName: Rule = (value) => {
  const v = value.trim()
  if (!v) return t('displayName.required')
  if (v.length > DISPLAY_NAME_MAX_LENGTH)
    return t('displayName.max', { max: DISPLAY_NAME_MAX_LENGTH })
  return null
}

export const bio: Rule = (value) =>
  value.length > BIO_MAX_LENGTH ? t('bio.max', { max: BIO_MAX_LENGTH }) : null

export const language: Rule = (value) =>
  /^[a-z]{2}(-[A-Z]{2})?$/.test(value) ? null : t('language.invalid')

export const timeZone: Rule = (value) => {
  if (!value) return t('timeZone.required')
  try {
    new Intl.DateTimeFormat('de', { timeZone: value })
    return null
  } catch {
    return t('timeZone.unknown')
  }
}

export type Schema<T> = { [K in keyof T]?: Rule }

/** Wendet ein Regelset auf ein Objekt an und liefert nur die Felder mit Fehlern. */
export function validate<T extends Record<string, unknown>>(
  values: T,
  schema: Schema<T>,
): Partial<Record<keyof T, string>> {
  const errors: Partial<Record<keyof T, string>> = {}
  for (const key of Object.keys(schema) as (keyof T)[]) {
    const rule = schema[key]
    if (!rule) continue
    const message = rule(String(values[key] ?? ''))
    if (message) errors[key] = message
  }
  return errors
}

export const registerSchema = {
  displayName,
  email,
  password,
}

export const loginSchema = {
  email,
  password: loginPassword,
}

export const profileSchema = {
  displayName,
  bio,
  language,
  timeZone,
}
