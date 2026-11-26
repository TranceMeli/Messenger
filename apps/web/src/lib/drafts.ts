import { reactive } from 'vue'

const KEY = 'weeoo.drafts'

function load(): Record<string, string> {
  try {
    return JSON.parse(sessionStorage.getItem(KEY) ?? '{}') as Record<string, string>
  } catch {
    return {}
  }
}

/**
 * Entwürfe je Unterhaltung. Sie liegen nur im sessionStorage dieses Tabs und verschwinden mit ihm. Nachrichtentexte
 * gehören nicht dauerhaft in den Browser. Beim Abmelden werden sie gelöscht.
 */
export const drafts = reactive<Record<string, string>>(load())

export function setDraft(conversationId: string, text: string) {
  if (text.trim()) drafts[conversationId] = text
  else delete drafts[conversationId]
  try {
    sessionStorage.setItem(KEY, JSON.stringify(drafts))
  } catch {
    // Ohne Speicher gibt es eben keine Entwürfe über das Neuladen hinweg.
  }
}

export function clearDrafts() {
  for (const key of Object.keys(drafts)) delete drafts[key]
  try {
    sessionStorage.removeItem(KEY)
  } catch {
    // siehe oben
  }
}
