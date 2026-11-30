import type { GroupTopic } from '@weeoo/models'
import { t, type MessageKey } from '@/i18n'

export interface TopicStyle {
  label: string
  /** Hintergrund des Gruppenbildes (Themenfarben des Design Systems, Abschnitt 8). */
  background: string
  /** Schriftfarbe mit ausreichendem Kontrast auf dem Hintergrund. */
  foreground: string
}

const navy = '#17243a'

// Gruppenbilder zeigen Initialen, die mindestens 4,5 : 1 Kontrast brauchen (WCAG 2.1 AA für Text).
// Technologie, Kreativität und Projekte erreichten mit weißer Schrift nur 4,3, 4,1 und 4,3. Ihre Hintergründe sind
// deshalb einen Hauch dunkler als im Design System (Abschnitt 8), der Farbton bleibt.

export const topics: Record<GroupTopic, TopicStyle> = {
  General: {
    get label() {
      return t('topic.General' as MessageKey)
    },
    background: '#f4b72f',
    foreground: navy,
  },
  Technology: {
    get label() {
      return t('topic.Technology' as MessageKey)
    },
    background: '#3777bd',
    foreground: '#ffffff',
  },
  Creativity: {
    get label() {
      return t('topic.Creativity' as MessageKey)
    },
    background: '#8c5dc7',
    foreground: '#ffffff',
  },
  Gaming: {
    get label() {
      return t('topic.Gaming' as MessageKey)
    },
    background: '#e47b55',
    foreground: navy,
  },
  Learning: {
    get label() {
      return t('topic.Learning' as MessageKey)
    },
    background: '#2d9b87',
    foreground: navy,
  },
  Leisure: {
    get label() {
      return t('topic.Leisure' as MessageKey)
    },
    background: '#d47ba4',
    foreground: navy,
  },
  Projects: {
    get label() {
      return t('topic.Projects' as MessageKey)
    },
    background: '#617b65',
    foreground: '#ffffff',
  },
  Sport: {
    get label() {
      return t('topic.Sport' as MessageKey)
    },
    background: '#4d91c7',
    foreground: navy,
  },
}

export function topicStyle(topic: string): TopicStyle {
  return topics[topic as GroupTopic] ?? topics.General
}
