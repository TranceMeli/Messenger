import type { ReportReason } from '@weeoo/models'
import { t, type MessageKey } from '@/i18n'

/** Gründe für eine Meldung, in der Reihenfolge des Melden-Dialogs. */
const VALUES: ReportReason[] = ['Spam', 'Harassment', 'HateSpeech', 'InappropriateContent', 'Other']

/** Die Gründe mit Beschriftung in der gewählten Sprache. */
export function reportReasons(): { value: ReportReason; label: string }[] {
  return VALUES.map((value) => ({ value, label: t(`report.${value}` as MessageKey) }))
}

export function reasonLabel(reason: string): string {
  return reportReasons().find((r) => r.value === reason)?.label ?? reason
}
