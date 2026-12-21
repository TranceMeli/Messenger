import { toApiProblem } from '@weeoo/api-client'
import { t } from '@/i18n'

export interface FormError {
  /** Allgemeine Meldung für das ganze Formular. */
  message: string
  /** Meldungen pro Feld (Schlüssel wie im Formular, z. B. "email"). */
  fields: Record<string, string>
  /** Maschinenlesbarer Fehlercode des Servers (z. B. "EmailNotConfirmed"), wenn es einen gibt. */
  code?: string
}

/** Macht aus einem API-Fehler verständliche Meldungen für Formulare, in der gewählten Sprache. */
export function toFormError(error: unknown): FormError {
  const problem = toApiProblem(error)
  const fields: Record<string, string> = {}
  for (const [key, messages] of Object.entries(problem.errors ?? {})) {
    if (messages[0]) fields[key] = messages[0]
  }

  let message = problem.title ?? t('error.generic')
  if (problem.status === 429) message = t('error.tooMany')
  if (problem.status && problem.status >= 500) message = t('error.server')

  return { message, fields, code: problem.code }
}
