/**
 * Ein Themenbereich der Texte. Die englische Fassung muss genau die Schlüssel der deutschen haben (und umgekehrt),
 * sonst meldet TypeScript einen Fehler. Schlüssel beginnen mit dem Namen des Bereichs.
 */
export function area<D extends Record<string, string>>(de: D, en: { [K in keyof D]: string }) {
  return { de, en }
}
