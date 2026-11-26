import { toApiProblem } from '@weeoo/api-client'

export interface FormError {
  /** Allgemeine Meldung für das ganze Formular. */
  message: string
  /** Meldungen pro Feld (Schlüssel wie im Formular, z. B. "email"). */
  fields: Record<string, string>
}

/** Übersetzt einen API-Fehler in verständliche deutsche Meldungen für Formulare. */
export function toFormError(error: unknown): FormError {
  const problem = toApiProblem(error)
  const fields: Record<string, string> = {}
  for (const [key, messages] of Object.entries(problem.errors ?? {})) {
    if (messages[0]) fields[key] = messages[0]
  }

  let message = problem.title ?? 'Es ist ein Fehler aufgetreten. Bitte versuche es erneut.'
  if (problem.status === 429)
    message = 'Zu viele Versuche. Bitte warte kurz und versuche es erneut.'
  if (problem.status && problem.status >= 500)
    message = 'Der Server hat ein Problem. Bitte versuche es später erneut.'

  return { message, fields }
}
