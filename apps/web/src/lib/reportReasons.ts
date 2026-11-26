import type { ReportReason } from '@weeoo/models'

/** Gründe für eine Meldung, in der Reihenfolge des Melden-Dialogs. */
export const reportReasons: { value: ReportReason; label: string }[] = [
  { value: 'Spam', label: 'Spam oder Werbung' },
  { value: 'Harassment', label: 'Belästigung oder Beleidigung' },
  { value: 'HateSpeech', label: 'Hassrede oder Diskriminierung' },
  { value: 'InappropriateContent', label: 'Unangemessene Inhalte' },
  { value: 'Other', label: 'Etwas anderes' },
]

export function reasonLabel(reason: string): string {
  return reportReasons.find((r) => r.value === reason)?.label ?? reason
}
