import { locale } from '@weeoo/i18n'

/**
 * Der feste Katalog (Kategorien, Interessen, Ziele) kommt vom Server auf Deutsch. Für die englische Oberfläche steht
 * hier die Übersetzung, gefunden über den deutschen Namen. Eigene Vorschläge von Mitgliedern und unbekannte Einträge
 * erscheinen so, wie der Server sie liefert.
 */
const EN: Record<string, string> = {
  // Kategorien
  Kreativ: 'Creative',
  'Technik & Wissen': 'Tech & knowledge',
  Freizeit: 'Leisure',
  // Interessen
  Zeichnen: 'Drawing',
  Musik: 'Music',
  Musikproduktion: 'Music production',
  Fotografie: 'Photography',
  'Kreative Projekte': 'Creative projects',
  Programmierung: 'Programming',
  Technologie: 'Technology',
  Wissenschaft: 'Science',
  Gesellschaft: 'Society',
  Gaming: 'Gaming',
  'Filme und Serien': 'Movies and series',
  Bücher: 'Books',
  Sport: 'Sport',
  Kochen: 'Cooking',
  Reisen: 'Travel',
  // Ziele
  'Neue Menschen kennenlernen': 'Meet new people',
  'Offen für neue Kontakte': 'Open to new contacts',
  'Ungezwungener Austausch': 'Casual conversation',
  'Locker quatschen': 'Chatting casually',
  'Gemeinsame Hobbys': 'Shared hobbies',
  'Zusammen spielen, hören, schauen': 'Playing, listening and watching together',
  'Lernen und Wissensaustausch': 'Learning and sharing knowledge',
  'Voneinander lernen': 'Learning from each other',
  'Gemeinsame Projekte': 'Shared projects',
  'Etwas zusammen bauen oder gestalten': 'Building or creating something together',
  Freizeitaktivitäten: 'Leisure activities',
  'Gemeinsam etwas unternehmen': 'Doing something together',
  'Diskussionen und unterschiedliche Perspektiven': 'Discussions and different perspectives',
  'Meinungen austauschen': 'Exchanging opinions',
  'Kreative Zusammenarbeit': 'Creative collaboration',
  'Gemeinsam kreativ arbeiten': 'Working creatively together',
}

/** Der Name oder die Beschreibung eines Katalogeintrags in der gewählten Sprache. */
export function catalogText(german: string): string {
  return locale.value === 'en' ? (EN[german] ?? german) : german
}
