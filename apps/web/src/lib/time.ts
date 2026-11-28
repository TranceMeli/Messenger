/** Die API liefert UTC ohne Zeitzonen-Suffix. Ohne „Z“ würde der Browser die Zeit als Ortszeit lesen. */
export function parseUtc(iso: string): Date {
  return new Date(/[zZ]|[+-]\d{2}:\d{2}$/.test(iso) ? iso : `${iso}Z`)
}

/** „gerade eben“, „vor 3 Min.“, „vor 2 Std.“, „vor 4 Tagen“. */
export function formatAgo(iso: string, now: Date = new Date()): string {
  const seconds = Math.max(0, Math.floor((now.getTime() - parseUtc(iso).getTime()) / 1000))
  if (seconds < 60) return 'gerade eben'
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60) return `vor ${minutes} Min.`
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return `vor ${hours} Std.`
  const days = Math.floor(hours / 24)
  return days === 1 ? 'vor 1 Tag' : `vor ${days} Tagen`
}

/**
 * „Zuletzt online“ auf den Tag genau: „heute“, „gestern“, „vor 3 Tagen“, ab einer Woche „vor über einer Woche“. Der
 * Server rundet auf den Tag, damit niemand sekundengenau nachsehen kann, wann jemand da war.
 */
export function formatLastSeen(iso: string, now: Date = new Date()): string {
  const day = parseUtc(iso)
  const startOf = (d: Date) => Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate())
  const days = Math.round((startOf(now) - startOf(day)) / 86_400_000)
  if (days <= 0) return 'heute online'
  if (days === 1) return 'zuletzt gestern online'
  if (days < 7) return `zuletzt vor ${days} Tagen online`
  return 'zuletzt vor über einer Woche online'
}
