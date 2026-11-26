import type { GroupTopic } from '@weeoo/models'

export interface TopicStyle {
  label: string
  /** Hintergrund des Gruppenbildes (Themenfarben des Design Systems, Abschnitt 8). */
  background: string
  /** Schriftfarbe mit ausreichendem Kontrast auf dem Hintergrund. */
  foreground: string
}

const navy = '#17243a'

export const topics: Record<GroupTopic, TopicStyle> = {
  General: { label: 'Allgemein', background: '#f4b72f', foreground: navy },
  Technology: { label: 'Technologie', background: '#397cc5', foreground: '#ffffff' },
  Creativity: { label: 'Kreativität', background: '#9865d8', foreground: '#ffffff' },
  Gaming: { label: 'Gaming', background: '#e47b55', foreground: navy },
  Learning: { label: 'Lernen', background: '#2d9b87', foreground: navy },
  Leisure: { label: 'Freizeit', background: '#d47ba4', foreground: navy },
  Projects: { label: 'Projekte', background: '#66816a', foreground: '#ffffff' },
  Sport: { label: 'Sport', background: '#4d91c7', foreground: navy },
}

export function topicStyle(topic: string): TopicStyle {
  return topics[topic as GroupTopic] ?? topics.General
}
