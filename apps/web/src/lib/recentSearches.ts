import { reactive } from 'vue'

const KEY = 'weeoo.recentSearches'
const MAX = 6

function load(): string[] {
  try {
    const parsed: unknown = JSON.parse(sessionStorage.getItem(KEY) ?? '[]')
    return Array.isArray(parsed) ? parsed.filter((x): x is string => typeof x === 'string') : []
  } catch {
    return []
  }
}

/**
 * Letzte Suchbegriffe. Wie die Entwürfe liegen sie nur im sessionStorage dieses Tabs: Was jemand sucht, gehört nicht
 * dauerhaft in den Browser. Beim Abmelden werden sie gelöscht.
 */
export const recentSearches = reactive<string[]>(load())

function save() {
  try {
    sessionStorage.setItem(KEY, JSON.stringify(recentSearches))
  } catch {
    // Ohne Speicher gibt es eben keinen Verlauf über das Neuladen hinweg.
  }
}

export function rememberSearch(query: string) {
  const q = query.trim()
  if (!q) return
  const without = recentSearches.filter((x) => x.toLowerCase() !== q.toLowerCase())
  recentSearches.splice(0, recentSearches.length, q, ...without.slice(0, MAX - 1))
  save()
}

export function forgetSearch(query: string) {
  const index = recentSearches.indexOf(query)
  if (index >= 0) recentSearches.splice(index, 1)
  save()
}

export function clearRecentSearches() {
  recentSearches.splice(0, recentSearches.length)
  save()
}
