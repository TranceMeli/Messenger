import type { MatchReason } from '@weeoo/models'
import { t, type MessageKey } from '@/i18n'
import { catalogText } from '@/lib/catalog'

/** „A“, „A und B“, „A, B und C“. */
export function joinList(items: string[]): string {
  if (items.length <= 1) return items[0] ?? ''
  return `${items.slice(0, -1).join(', ')} ${t('reason.list.and')} ${items[items.length - 1]}`
}

const TIMES = ['Morning', 'Afternoon', 'Evening', 'Weekend']
const SIZES = ['Small', 'Medium', 'Large']

const timeText = (code: string) =>
  TIMES.includes(code) ? t(`reason.time.${code}` as MessageKey) : code
const sizeText = (code: string) =>
  SIZES.includes(code) ? t(`reason.size.${code}` as MessageKey) : ''

/**
 * Macht aus dem Code eines Zuordnungsgrunds einen verständlichen Satz.
 * Die API liefert bewusst nur Code und Details, damit Texte hier änderbar bleiben.
 * Unbekannte Codes ergeben `null` und werden nicht angezeigt.
 */
export function describeReason(reason: MatchReason): string | null {
  const list = joinList(reason.items.map(catalogText))
  switch (reason.code) {
    case 'shared_interests':
      return t('reason.shared_interests', { list })
    case 'shared_goals':
      return t('reason.shared_goals', { list })
    case 'similar_activity_times':
      return t('reason.similar_activity_times', { list: joinList(reason.items.map(timeText)) })
    case 'group_size_fit': {
      const size = reason.items[0] ? sizeText(reason.items[0]) : ''
      return size ? t('reason.group_size_fit', { size }) : t('reason.group_size_fit_plain')
    }
    case 'complementary_interests':
      return t('reason.complementary_interests', { list })
    case 'new_perspectives':
      return t('reason.new_perspectives', { list })
    default:
      return null
  }
}

export function describeReasons(reasons: MatchReason[]): string[] {
  return reasons.map(describeReason).filter((text): text is string => text !== null)
}
