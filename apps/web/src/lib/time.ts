import { t } from '@/i18n'

/** Die API liefert UTC ohne Zeitzonen-Suffix. Ohne „Z“ würde der Browser die Zeit als Ortszeit lesen. */
export function parseUtc(iso: string): Date {
  return new Date(/[zZ]|[+-]\d{2}:\d{2}$/.test(iso) ? iso : `${iso}Z`)
}

/** „gerade eben“, „vor 3 Min.“, „vor 2 Std.“, „vor 4 Tagen“. */
export function formatAgo(iso: string, now: Date = new Date()): string {
  const seconds = Math.max(0, Math.floor((now.getTime() - parseUtc(iso).getTime()) / 1000))
  if (seconds < 60) return t('time.justNow')
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60) return t('time.minutesAgo', { count: minutes })
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return t('time.hoursAgo', { count: hours })
  const days = Math.floor(hours / 24)
  return t.plural('time.daysAgo', days)
}

/**
 * „Zuletzt online“ auf den Tag genau: „heute“, „gestern“, „vor 3 Tagen“, ab einer Woche „vor über einer Woche“. Der
 * Server rundet auf den Tag, damit niemand sekundengenau nachsehen kann, wann jemand da war.
 */
export function formatLastSeen(iso: string, now: Date = new Date()): string {
  const day = parseUtc(iso)
  const startOf = (d: Date) => Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate())
  const days = Math.round((startOf(now) - startOf(day)) / 86_400_000)
  if (days <= 0) return t('time.onlineToday')
  if (days === 1) return t('time.onlineYesterday')
  if (days < 7) return t('time.onlineDaysAgo', { count: days })
  return t('time.onlineLongAgo')
}
