import type { MatchReason } from '@weeoo/models'

/** „A“, „A und B“, „A, B und C“. */
export function joinList(items: string[]): string {
  if (items.length <= 1) return items[0] ?? ''
  return `${items.slice(0, -1).join(', ')} und ${items[items.length - 1]}`
}

const times: Record<string, string> = {
  Morning: 'morgens',
  Afternoon: 'nachmittags',
  Evening: 'abends',
  Weekend: 'am Wochenende',
}

const sizes: Record<string, string> = {
  Small: 'klein',
  Medium: 'mittelgroß',
  Large: 'groß',
}

/**
 * Macht aus dem Code eines Zuordnungsgrunds einen verständlichen Satz (Prompt 4.4).
 * Die API liefert bewusst nur Code und Details, damit Texte hier änderbar bleiben.
 * Unbekannte Codes ergeben `null` und werden nicht angezeigt.
 */
export function describeReason(reason: MatchReason): string | null {
  const list = joinList(reason.items)
  switch (reason.code) {
    case 'shared_interests':
      return `Ihr interessiert euch für ${list}.`
    case 'shared_goals':
      return `Ihr habt ähnliche Ziele: ${list}.`
    case 'similar_activity_times':
      return `Ihr seid zu ähnlichen Zeiten aktiv: ${joinList(reason.items.map((t) => times[t] ?? t))}.`
    case 'group_size_fit': {
      const size = reason.items[0] ? (sizes[reason.items[0]] ?? '') : ''
      return size
        ? `Die Gruppe ist ${size}, so wie du es dir wünschst.`
        : 'Die Gruppengröße passt zu deinem Wunsch.'
    }
    case 'complementary_interests':
      return `Du bringst Neues mit: ${list}.`
    case 'new_perspectives':
      return `Hier entdeckst du Neues: ${list}.`
    default:
      return null
  }
}

export function describeReasons(reasons: MatchReason[]): string[] {
  return reasons.map(describeReason).filter((text): text is string => text !== null)
}
