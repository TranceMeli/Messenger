import { deflateSync } from 'node:zlib'
import { expect, test, type Page } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

// Wie in den anderen Chat-Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

/** Legt Screenshots für die Sichtprüfung ab, wenn CHAT_SHOTS gesetzt ist. */
async function shot(page: Page, name: string) {
  if (process.env.CHAT_SHOTS)
    await page.screenshot({ path: `${process.env.CHAT_SHOTS}/${name}.png` })
}

const composer = (page: Page) => page.getByTestId('composer')
const list = (page: Page) => page.getByTestId('message-list')

// --- Testdateien, die der Test selbst erzeugt ------------------------------------------------------------------

const crcTable = Array.from({ length: 256 }, (_, n) => {
  let c = n
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1
  return c >>> 0
})
const crc32 = (buf: Buffer) => {
  let c = 0xffffffff
  for (const byte of buf) c = crcTable[(c ^ byte) & 0xff]! ^ (c >>> 8)
  return (c ^ 0xffffffff) >>> 0
}
function chunk(type: string, data: Buffer) {
  const length = Buffer.alloc(4)
  length.writeUInt32BE(data.length)
  const body = Buffer.concat([Buffer.from(type, 'ascii'), data])
  const crc = Buffer.alloc(4)
  crc.writeUInt32BE(crc32(body))
  return Buffer.concat([length, body, crc])
}

/** Ein echtes PNG mit Farbverlauf, damit Vorschau und Bildansicht etwas zeigen. */
function makePng(width: number, height: number): Buffer {
  const header = Buffer.alloc(13)
  header.writeUInt32BE(width, 0)
  header.writeUInt32BE(height, 4)
  header.writeUInt8(8, 8) // Tiefe
  header.writeUInt8(2, 9) // Farbe RGB
  const rows: Buffer[] = []
  for (let y = 0; y < height; y++) {
    const row = Buffer.alloc(1 + width * 3)
    for (let x = 0; x < width; x++) {
      row[1 + x * 3] = Math.round((x / width) * 255)
      row[2 + x * 3] = Math.round((y / height) * 200)
      row[3 + x * 3] = 160
    }
    rows.push(row)
  }
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header),
    chunk('IDAT', deflateSync(Buffer.concat(rows))),
    chunk('IEND', Buffer.alloc(0)),
  ])
}

const pdf = Buffer.from(
  '%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n',
)

const messageWith = (page: Page, text: string) =>
  list(page).locator('[data-testid^="message-"]').filter({ hasText: text }).first()

test('Dateien senden: Bild mit Vorschau und Ansicht, Dokument zum Herunterladen, Fehler, Löschen', async ({
  browser,
  request,
}) => {
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]

  const a = await signInAs(browser, anna.email)
  const b = await signInAs(browser, bea.email)

  try {
    await a.page.goto('/chats')
    const row = a.page.getByTestId('chats-view').getByRole('link').first()
    await expect(row).toBeVisible({ timeout: 25_000 })
    await row.click()
    await expect(a.page).toHaveURL(/\/chat\/[0-9a-f-]+$/)
    const chatUrl = new URL(a.page.url()).pathname
    await b.page.goto(chatUrl)
    await expect(composer(b.page)).toBeVisible()

    // 1. Anna wählt ein Foto über das Menü und schreibt eine Beschriftung dazu. Bea sieht Vorschau und Text live.
    await composer(a.page).fill('Schau mal, der Ausblick')
    await a.page.getByTestId('attach').click()
    await expect(a.page.getByRole('menu', { name: 'Anhängen' })).toContainText('Bis 10 MB')
    await shot(a.page, 'media-01-anhaengen-menue')
    // Der Klick auf „Foto wählen“ öffnet die Systemauswahl. Der Test setzt die Datei direkt am Eingabefeld.
    await a.page
      .getByTestId('image-input')
      .setInputFiles({ name: 'Ausblick.png', mimeType: 'image/png', buffer: makePng(640, 400) })

    await expect(
      messageWith(a.page, 'Schau mal, der Ausblick').getByTestId('attachment-image'),
    ).toBeVisible()
    await expect(composer(a.page)).toHaveValue('')
    for (const page of [a.page, b.page]) {
      const message = messageWith(page, 'Schau mal, der Ausblick')
      await expect(message.getByRole('img', { name: 'Ausblick.png' })).toBeVisible()
      // Das Bild ist wirklich geladen (mit Anmeldung), nicht nur ein leeres Element.
      await expect
        .poll(() => message.locator('img').evaluate((img: HTMLImageElement) => img.naturalWidth))
        .toBeGreaterThan(0)
    }
    await shot(b.page, 'media-02-bild-im-chat')
    // Die Chat-Liste nennt die Art der Datei, ohne Dateinamen.
    await expect(b.page.getByTestId('chats-view')).toContainText('Foto: Schau mal, der Ausblick')

    // 2. Bea öffnet die Bildansicht: Original, Name, Absender, Beschriftung. Esc schließt, der Fokus kehrt zurück.
    await messageWith(b.page, 'Schau mal, der Ausblick').getByTestId('attachment-open').click()
    const viewer = b.page.getByTestId('image-viewer')
    await expect(viewer).toBeVisible()
    await expect(viewer).toContainText('Ausblick.png')
    await expect(viewer).toContainText('anna')
    await expect(viewer.getByTestId('viewer-caption')).toHaveText('Schau mal, der Ausblick')
    await expect
      .poll(() =>
        viewer.getByTestId('viewer-image').evaluate((img: HTMLImageElement) => img.naturalWidth),
      )
      .toBe(640)
    await expect(viewer.getByTestId('viewer-close')).toBeFocused()
    await shot(b.page, 'media-03-bildansicht')
    await b.page.keyboard.press('Escape')
    await expect(viewer).toBeHidden()
    await expect(
      messageWith(b.page, 'Schau mal, der Ausblick').getByTestId('attachment-open'),
    ).toBeFocused()

    // 3. Ein Dokument erscheint als Zeile mit Größe und Typ. Bea lädt es herunter.
    await a.page
      .getByTestId('file-input')
      .setInputFiles({ name: 'Plan.pdf', mimeType: 'application/pdf', buffer: pdf })
    const document = messageWith(b.page, 'Plan.pdf')
    await expect(document.getByTestId('attachment-file')).toContainText('PDF')
    await expect(document.getByTestId('attachment-file')).toContainText('Byte')
    await shot(b.page, 'media-04-dokument')
    const download = b.page.waitForEvent('download')
    await document.getByTestId('attachment-download').click()
    expect((await download).suggestedFilename()).toBe('Plan.pdf')

    // 4. Ein Programm mit der Endung „.jpg“ besteht die Vorabprüfung, aber nicht die des Servers: Es wird abgelehnt,
    //    nichts wird gespeichert, und der Chat bietet „Andere Datei wählen“ statt eines sinnlosen „Erneut senden“.
    await a.page.getByTestId('image-input').setInputFiles({
      name: 'urlaub.jpg',
      mimeType: 'image/jpeg',
      buffer: Buffer.from([
        0x4d, 0x5a, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0xff, 0xff, 0x00,
        0x00,
      ]),
    })
    await expect(a.page.getByTestId('local-error')).toContainText(
      'Dieser Dateityp ist nicht erlaubt',
    )
    await expect(a.page.getByTestId('replace')).toBeVisible()
    await expect(a.page.getByTestId('retry')).toHaveCount(0)
    await shot(a.page, 'media-05-fehler-typ')
    await expect(list(b.page).getByText('urlaub.jpg')).toHaveCount(0)
    await a.page.getByTestId('discard').click()

    // 5. Zu große Dateien werden schon im Browser abgewiesen, ohne den Upload zu beginnen.
    await a.page.getByTestId('file-input').setInputFiles({
      name: 'Rohdaten.pdf',
      mimeType: 'application/pdf',
      buffer: Buffer.concat([pdf, Buffer.alloc(11 * 1024 * 1024)]),
    })
    await expect(a.page.getByTestId('local-error')).toHaveText(
      'Zu groß. Erlaubt sind bis zu 10 MB.',
    )
    await shot(a.page, 'media-06-fehler-groesse')
    await a.page.getByTestId('discard').click()

    // 6. Annas Foto löschen: Bei Bea verschwinden Bild und Text, die Datei ist nicht mehr abrufbar.
    const own = messageWith(a.page, 'Schau mal, der Ausblick')
    await own.hover()
    await own.getByTestId('message-menu').click()
    await own.getByTestId('menu-delete').click()
    await a.page.getByTestId('confirm-delete').click()
    await expect(list(b.page).getByTestId('attachment-image')).toHaveCount(0)
    await expect(list(b.page).getByText('Schau mal, der Ausblick')).toHaveCount(0)
    await expect(list(b.page).getByTestId('deleted-message').first()).toBeVisible()
    await shot(b.page, 'media-07-geloescht')
  } finally {
    for (const session of [a, b]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})

test('Dateien sind ohne Anmeldung und für Außenstehende nicht abrufbar', async ({
  browser,
  request,
}) => {
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const outsider = await createWaitingAccount(request, 'emil', [1, 6, 9])
  const accounts = [anna, bea, carl, dora, outsider]

  const a = await signInAs(browser, anna.email)
  try {
    await a.page.goto('/chats')
    const row = a.page.getByTestId('chats-view').getByRole('link').first()
    await expect(row).toBeVisible({ timeout: 25_000 })
    await row.click()
    await expect(a.page).toHaveURL(/\/chat\/[0-9a-f-]+$/)
    const conversationId = new URL(a.page.url()).pathname.split('/').pop()!
    await a.page
      .getByTestId('image-input')
      .setInputFiles({ name: 'Geheim.png', mimeType: 'image/png', buffer: makePng(64, 64) })
    await expect(a.page.getByTestId('attachment-image')).toBeVisible()

    const url = `/api/conversations/${conversationId}/messages/1/attachment`
    // Mitglied mit Anmeldung: erlaubt. Ohne Anmeldung und als Außenstehender: nein.
    expect((await request.get(url, { headers: anna.headers })).status()).toBe(200)
    expect((await request.get(url)).status()).toBe(401)
    expect((await request.get(url, { headers: outsider.headers })).status()).toBe(404)
  } finally {
    await a.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
