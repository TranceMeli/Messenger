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
const messageWith = (page: Page, text: string) =>
  list(page).locator('[data-testid^="message-"]').filter({ hasText: text }).first()

async function write(page: Page, text: string) {
  await composer(page).fill(text)
  await composer(page).press('Enter')
  await expect(list(page).getByText(text, { exact: true })).toBeVisible()
}

async function menuOf(page: Page, text: string) {
  const message = messageWith(page, text)
  await message.hover()
  await message.getByTestId('message-menu').click()
  return message
}

test('Antworten mit Zitat und Reaktionen, live bei den anderen', async ({ browser, request }) => {
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]

  const a = await signInAs(browser, anna.email)
  const b = await signInAs(browser, bea.email)
  const c = await signInAs(browser, carl.email)

  try {
    await a.page.goto('/chats')
    const row = a.page.getByTestId('chats-view').getByRole('link').first()
    await expect(row).toBeVisible({ timeout: 25_000 })
    await row.click()
    await expect(a.page).toHaveURL(/\/chat\/[0-9a-f-]+$/)
    const chatUrl = new URL(a.page.url()).pathname
    await b.page.goto(chatUrl)
    await c.page.goto(chatUrl)
    await expect(composer(b.page)).toBeVisible()
    await expect(composer(c.page)).toBeVisible()

    // 1. Anna fragt, Bea antwortet über das Menü. Die Leiste über dem Feld zeigt, worauf sie antwortet.
    await write(a.page, 'Wann treffen wir uns?')
    await expect(list(b.page).getByText('Wann treffen wir uns?')).toBeVisible()
    const original = await menuOf(b.page, 'Wann treffen wir uns?')
    await original.getByTestId('menu-reply').click()
    await expect(b.page.getByTestId('reply-bar')).toContainText('Antwort an anna')
    await expect(composer(b.page)).toBeFocused()
    await shot(b.page, 'reply-01-antwort-schreiben')
    await write(b.page, 'Um 18 Uhr')
    await expect(b.page.getByTestId('reply-bar')).toBeHidden()

    // Alle sehen das Zitat in der Antwort, auch Carl live ohne Neuladen.
    for (const page of [a.page, b.page, c.page]) {
      await expect(messageWith(page, 'Um 18 Uhr').getByTestId('reply-quote')).toContainText(
        'Wann treffen wir uns?',
      )
    }
    await expect(messageWith(a.page, 'Um 18 Uhr').getByTestId('reply-quote')).toContainText('Du')
    await shot(c.page, 'reply-02-zitat')

    // 2. Ein Tipp auf das Zitat springt zur Originalnachricht und hebt sie hervor.
    await messageWith(c.page, 'Um 18 Uhr').getByTestId('reply-quote').click()
    await expect(messageWith(c.page, 'Wann treffen wir uns?')).toHaveClass(/ring-2/)

    // 3. Carl reagiert über die Leiste im Menü. Anna und Bea sehen den Zähler sofort.
    const forCarl = await menuOf(c.page, 'Wann treffen wir uns?')
    await shot(c.page, 'reply-03-menue-reaktionen')
    await forCarl.getByTestId('react-🎉').click()
    for (const page of [a.page, b.page, c.page]) {
      await expect(
        messageWith(page, 'Wann treffen wir uns?').getByTestId('reaction-🎉'),
      ).toContainText('1')
    }
    await expect(
      messageWith(c.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉'),
    ).toHaveAttribute('aria-pressed', 'true')
    await expect(
      messageWith(a.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉'),
    ).toHaveAttribute('aria-pressed', 'false')

    // 4. Anna schließt sich per Tipp auf den Chip an: Zähler 2, bei ihr als „von mir“ markiert.
    await messageWith(a.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉').click()
    await expect(
      messageWith(b.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉'),
    ).toContainText('2')
    await expect(
      messageWith(a.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉'),
    ).toHaveAttribute('aria-pressed', 'true')
    await shot(b.page, 'reply-04-reaktionen')

    // 5. „Wer hat reagiert?“ nennt Personen, die eigene als „Du“.
    const forAnna = await menuOf(a.page, 'Wann treffen wir uns?')
    await forAnna.getByTestId('menu-reactions').click()
    const dialog = a.page.getByRole('dialog')
    await expect(dialog).toContainText('carl')
    await expect(dialog).toContainText('Du')
    await shot(a.page, 'reply-05-wer-hat-reagiert')
    await a.page.keyboard.press('Escape')

    // 6. Carl nimmt seine Reaktion zurück: Zähler wieder 1.
    await messageWith(c.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉').click()
    await expect(
      messageWith(b.page, 'Wann treffen wir uns?').getByTestId('reaction-🎉'),
    ).toContainText('1')

    // 7. Anna löscht ihre Frage. Reaktionen verschwinden, das Zitat zeigt nur noch „Nachricht gelöscht“, nie den Text.
    const toDelete = await menuOf(a.page, 'Wann treffen wir uns?')
    await toDelete.getByTestId('menu-delete').click()
    await a.page.getByTestId('confirm-delete').click()
    await expect(list(b.page).getByText('Wann treffen wir uns?')).toHaveCount(0)
    await expect(list(b.page).getByTestId('reactions')).toHaveCount(0)
    await expect(messageWith(b.page, 'Um 18 Uhr').getByTestId('reply-quote')).toContainText(
      'Nachricht gelöscht',
    )
    await shot(b.page, 'reply-06-original-geloescht')

    // 8. Auf Gelöschtes lässt sich nicht antworten, es gibt dort kein Menü mehr.
    await expect(
      list(b.page)
        .getByTestId('deleted-message')
        .first()
        .locator('xpath=..')
        .getByTestId('message-menu'),
    ).toHaveCount(0)
  } finally {
    for (const session of [a, b, c]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
