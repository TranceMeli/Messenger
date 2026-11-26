/**
 * Client-seitige Validierung. Sie spiegelt die FluentValidation-Regeln der API und dient nur der schnellen
 * Rückmeldung. Maßgeblich ist immer die serverseitige Prüfung.
 */

export const PASSWORD_MIN_LENGTH = 10
export const DISPLAY_NAME_MAX_LENGTH = 50
export const BIO_MAX_LENGTH = 280

/** Mindestangabe im Onboarding. Muss zum Wert `MatchingPolicy.MinInterests` der API passen. */
export const MIN_INTERESTS = 3

/** Gibt eine Fehlermeldung zurück oder `null`, wenn der Wert gültig ist. */
export type Rule = (value: string) => string | null

export const email: Rule = (value) => {
  const v = value.trim()
  if (!v) return 'Bitte gib deine E-Mail-Adresse ein.'
  if (v.length > 254) return 'Die E-Mail-Adresse ist zu lang.'
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v)) return 'Bitte gib eine gültige E-Mail-Adresse ein.'
  return null
}

export const password: Rule = (value) => {
  if (!value) return 'Bitte gib ein Passwort ein.'
  if (value.length < PASSWORD_MIN_LENGTH)
    return `Das Passwort braucht mindestens ${PASSWORD_MIN_LENGTH} Zeichen.`
  if (!/[a-z]/.test(value)) return 'Das Passwort braucht mindestens einen Kleinbuchstaben.'
  if (!/[A-Z]/.test(value)) return 'Das Passwort braucht mindestens einen Großbuchstaben.'
  if (!/[0-9]/.test(value)) return 'Das Passwort braucht mindestens eine Ziffer.'
  return null
}

/** Beim Login prüfen wir nur, dass etwas eingegeben wurde. Die Regeln gelten bei der Registrierung. */
export const loginPassword: Rule = (value) => (value ? null : 'Bitte gib dein Passwort ein.')

export const displayName: Rule = (value) => {
  const v = value.trim()
  if (!v) return 'Bitte gib einen Anzeigenamen ein.'
  if (v.length > DISPLAY_NAME_MAX_LENGTH)
    return `Der Anzeigename darf höchstens ${DISPLAY_NAME_MAX_LENGTH} Zeichen lang sein.`
  return null
}

export const bio: Rule = (value) =>
  value.length > BIO_MAX_LENGTH
    ? `Die Kurzbeschreibung darf höchstens ${BIO_MAX_LENGTH} Zeichen lang sein.`
    : null

export const language: Rule = (value) =>
  /^[a-z]{2}(-[A-Z]{2})?$/.test(value)
    ? null
    : 'Die Sprache muss ein Code wie „de“ oder „en-GB“ sein.'

export const timeZone: Rule = (value) => {
  if (!value) return 'Bitte wähle eine Zeitzone.'
  try {
    new Intl.DateTimeFormat('de', { timeZone: value })
    return null
  } catch {
    return 'Die Zeitzone ist unbekannt.'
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
