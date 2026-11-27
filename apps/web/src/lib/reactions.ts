/**
 * Die feste Auswahl an Reaktionen. Muss zur Liste `Reactions.Allowed` der API passen, die Reihenfolge ist die der Anzeige.
 * Der Server entscheidet, welche Emojis gelten.
 */
export const REACTION_EMOJIS = ['👍', '❤️', '😂', '😮', '🙏', '🎉'] as const

/** Sprechende Namen für Screenreader, denn ein Emoji allein wird je nach Gerät unterschiedlich vorgelesen. */
export const REACTION_NAMES: Record<string, string> = {
  '👍': 'Daumen hoch',
  '❤️': 'Herz',
  '😂': 'Lachen',
  '😮': 'Staunen',
  '🙏': 'Danke',
  '🎉': 'Feiern',
}

export const reactionName = (emoji: string) => REACTION_NAMES[emoji] ?? emoji
