import { numberFormat } from '@weeoo/i18n'
import type { Attachment } from '@weeoo/models'
import { t } from '@/i18n'

/** So groß darf eine Datei sein. Muss zu `Media:MaxBytes` der API passen (Vorgabe 10 MB), der Server entscheidet. */
export const MAX_ATTACHMENT_BYTES = 10 * 1024 * 1024

const IMAGE_EXTENSIONS = ['jpg', 'jpeg', 'png', 'gif', 'webp']
const DOCUMENT_EXTENSIONS = ['pdf', 'txt', 'csv', 'docx', 'xlsx', 'pptx']

/** Für die Dateiauswahl des Browsers. Der Server erkennt den Typ trotzdem selbst am Inhalt. */
export const IMAGE_ACCEPT = IMAGE_EXTENSIONS.map((e) => `.${e}`).join(',')
export const FILE_ACCEPT = [...IMAGE_EXTENSIONS, ...DOCUMENT_EXTENSIONS]
  .map((e) => `.${e}`)
  .join(',')

export const extensionOf = (name: string) => name.split('.').pop()?.toLowerCase() ?? ''

export const kindOfFile = (file: { name: string }): Attachment['kind'] =>
  IMAGE_EXTENSIONS.includes(extensionOf(file.name)) ? 'Image' : 'File'

/**
 * Vorabprüfung, damit offensichtlich Falsches gar nicht erst hochgeladen wird. Sie ist nur Komfort: Der Server prüft den
 * Inhalt selbst und lässt nur zu, was wirklich ein erlaubter Typ ist. Gibt eine Fehlermeldung zurück oder `null`.
 */
export function checkFile(file: { name: string; size: number }): string | null {
  if (file.size === 0) return t('file.empty')
  if (file.size > MAX_ATTACHMENT_BYTES)
    return t('file.tooBig', { max: formatBytes(MAX_ATTACHMENT_BYTES) })
  const extension = extensionOf(file.name)
  if (![...IMAGE_EXTENSIONS, ...DOCUMENT_EXTENSIONS].includes(extension)) return t('file.badType')
  return null
}

const number = { format: (n: number) => numberFormat({ maximumFractionDigits: 1 }).format(n) }

/** „1,4 MB“, „230 KB“, „12 Byte“. */
export function formatBytes(bytes: number): string {
  if (bytes < 1024) return t('file.bytes', { count: bytes })
  if (bytes < 1024 * 1024) return `${number.format(bytes / 1024)} KB`
  return `${number.format(bytes / 1024 / 1024)} MB`
}

/** Kurzer Typname für die Zeile unter dem Dateinamen: „PDF“, „Word“, „Text“ … */
export function typeLabel(contentType: string, fileName = ''): string {
  if (contentType.includes('pdf')) return 'PDF'
  if (contentType.includes('wordprocessingml')) return 'Word'
  if (contentType.includes('spreadsheetml')) return 'Excel'
  if (contentType.includes('presentationml')) return 'PowerPoint'
  if (contentType.includes('csv')) return 'CSV'
  if (contentType.startsWith('text/')) return 'Text'
  if (contentType.startsWith('image/')) return contentType.slice(6).toUpperCase()
  return extensionOf(fileName).toUpperCase() || t('file.generic')
}
