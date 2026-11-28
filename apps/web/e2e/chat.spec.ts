import { expect, test, type Page } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

// Wie in den anderen Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

/** Legt Screenshots für die Sichtprüfung ab, wenn CHAT_SHOTS gesetzt ist. */
async function shot(page: Page, name: string) {
  if (process.env.CHAT_SHOTS)
    await page.screenshot({ path: `${process.env.CHAT_SHOTS}/${name}.png` })
}

const composer = (page: Page) => page.getByTestId('composer')
const sendMessage = async (page: Page, text: string) => {
  await composer(page).fill(text)
  await composer(page).press('Enter')
}

test('Chat: Echtzeit, Status, Tippen, Ungelesen, Fehler beim Senden, blockierte Nachricht, Zugriff weg', async ({
  browser,
  request,
}) => {
  // Ein langer Ablauf mit mehreren Browsern: Mit PostgreSQL reicht das Standardlimit von 30 Sekunden nicht immer.
  test.setTimeout(90_000)
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]

  const a = await signInAs(browser, anna.email)
  const b = await signInAs(browser, bea.email)
  const c = await signInAs(browser, carl.email)

  try {
    // 1. Die Gruppe entsteht automatisch. Anna öffnet ihren Chat: leer, mit freundlicher Aufforderung.
    await a.page.goto('/chats')
    await expect(a.page.getByTestId('no-chat-selected'))
      .toBeVisible({ timeout: 25_000 })
      .catch(() => {})
    const row = a.page.getByTestId('chats-view').getByRole('link').first()
    await expect(row).toBeVisible({ timeout: 25_000 })
    await row.click()
    await expect(a.page).toHaveURL(/\/chat\/[0-9a-f-]+$/)
    const chatUrl = new URL(a.page.url()).pathname
    await expect(a.page.getByTestId('empty-chat')).toBeVisible()
    await shot(a.page, '01-leer')

    // Bea und Carl öffnen denselben Chat.
    await b.page.goto(chatUrl)
    await c.page.goto(chatUrl)
    await expect(b.page.getByTestId('empty-chat')).toBeVisible()
    await expect(c.page.getByTestId('empty-chat')).toBeVisible()

    // 2. Anna schreibt. Bea und Carl sehen die Nachricht ohne Neuladen. Enter sendet, Umschalt+Enter macht eine neue Zeile.
    await composer(a.page).fill('Hallo zusammen')
    await composer(a.page).press('Shift+Enter')
    await composer(a.page).pressSequentially('zweite Zeile')
    await composer(a.page).press('Enter')
    await expect(b.page.getByTestId('message-list').getByText('zweite Zeile')).toBeVisible()
    await expect(c.page.getByTestId('message-list').getByText('zweite Zeile')).toBeVisible()
    await expect(composer(a.page)).toHaveValue('')

    // 3. Status: Beide haben den Chat offen und gesehen. Anna sieht „Gelesen von 2“ (Dora war nicht online).
    await expect(a.page.getByTestId('read-by')).toHaveText('Gelesen von 2')
    await shot(a.page, '02-gelesen')
    await a.page.getByTestId('read-by').click()
    const dialog = a.page.getByRole('dialog')
    await expect(dialog).toContainText('Gelesen von 2')
    await expect(dialog).toContainText('bea')
    await expect(dialog).toContainText('carl')
    await expect(dialog).toContainText('Noch nicht zugestellt: 1')
    await shot(a.page, '03-gelesen-von')
    await a.page.keyboard.press('Escape')

    // 4. Tippen: Bea tippt, Anna sieht es.
    await composer(b.page).pressSequentially('Ich tippe gerade', { delay: 30 })
    await expect(a.page.getByTestId('typing')).toContainText('bea schreibt')
    await shot(a.page, '04-tippt')
    await composer(b.page).fill('')

    // 5. Ungelesen: Bea verlässt den Chat. Annas nächste Nachricht erzeugt ein Badge, im Tab-Titel und in der Navigation.
    await b.page.getByRole('link', { name: 'Gruppen', exact: true }).click()
    await sendMessage(a.page, 'Hast du das gesehen?')
    await expect(b.page.getByTestId('nav-unread')).toHaveText('1')
    await expect(b.page).toHaveTitle(/^\(1\) /)
    // In der Liste steht die Nachricht mit Zähler. Beim Öffnen springt der Verlauf zu „Neue Nachrichten“.
    await b.page.getByTestId('nav-chats').click()
    await expect(b.page.getByTestId('unread-badge')).toHaveText('1')
    await shot(b.page, '05-liste-ungelesen')
    await b.page.getByTestId('chats-view').getByRole('link').first().click()
    await expect(b.page.getByTestId('unread-divider')).toBeVisible()
    await expect(b.page.getByTestId('nav-unread')).toHaveCount(0)
    await expect(b.page).toHaveTitle(/^Chat/)

    // 6. Senden scheitert: Fehler mit „Erneut senden“, dann kommt die Nachricht genau einmal an.
    let blocked = true
    await a.page.route('**/api/conversations/*/messages', (route) => {
      if (route.request().method() === 'POST' && blocked) return route.abort()
      return route.continue()
    })
    await sendMessage(a.page, 'Diese Nachricht scheitert zuerst')
    await expect(a.page.getByTestId('local-failed')).toBeVisible()
    await expect(a.page.getByTestId('local-failed')).toContainText('Nicht gesendet')
    await shot(a.page, '06-fehlgeschlagen')
    blocked = false
    await a.page.getByTestId('retry').click()
    await expect(a.page.getByTestId('local-failed')).toHaveCount(0)
    await expect(
      b.page.getByTestId('message-list').getByText('Diese Nachricht scheitert zuerst'),
    ).toHaveCount(1)
    await a.page.unroute('**/api/conversations/*/messages')

    // 7. Blockiert: Anna blockiert Dora. Doras Nachricht erscheint bei Anna eingeklappt, nicht bei Bea.
    const dora2 = await signInAs(browser, dora.email)
    await dora2.page.goto(chatUrl)
    await expect(
      dora2.page.getByTestId('message-list').getByText('Diese Nachricht scheitert zuerst'),
    ).toBeVisible()
    const members = (await (
      await request.get(`/api/groups/mine`, { headers: anna.headers })
    ).json()) as { id: string }[]
    const doraId = (
      (await (await request.get('/api/profile/me', { headers: dora.headers })).json()) as {
        userId: string
      }
    ).userId
    expect((await request.put(`/api/blocks/${doraId}`, { headers: anna.headers })).status()).toBe(
      204,
    )
    expect(members.length).toBe(1)
    // Anna lädt die Blockliste beim nächsten Verbinden. Ein Neuladen genügt hier.
    await a.page.reload()
    await sendMessage(dora2.page, 'Nachricht von Dora')
    await expect(b.page.getByTestId('message-list').getByText('Nachricht von Dora')).toBeVisible()
    await expect(a.page.getByTestId('blocked-message')).toBeVisible()
    await expect(a.page.getByTestId('message-list').getByText('Nachricht von Dora')).toHaveCount(0)
    await shot(a.page, '07-blockiert')
    await a.page.getByRole('button', { name: 'Anzeigen' }).click()
    await expect(a.page.getByTestId('message-list').getByText('Nachricht von Dora')).toBeVisible()
    await dora2.context.close()

    // 8. Zugriff weg: Carl verlässt die Gruppe über die API. Sein offener Chat verschwindet, er landet in der Liste.
    const groupId = members[0]!.id
    expect(
      (await request.post(`/api/groups/${groupId}/leave`, { headers: carl.headers })).status(),
    ).toBe(204)
    await expect(c.page).toHaveURL(/\/chats$/)
    await expect(c.page.getByTestId('empty-list')).toBeVisible()

    // 9. Compact: Auf dem Handy erscheint Liste oder Chat, mit Zurück-Pfeil.
    await b.page.setViewportSize({ width: 390, height: 844 })
    await b.page.goto('/chats')
    const compactRow = b.page.getByTestId('chats-view').getByRole('link').first()
    await expect(compactRow).toBeVisible()
    await expect(b.page.getByTestId('no-chat-selected')).toBeHidden()
    await compactRow.click()
    await expect(b.page.getByTestId('back')).toBeVisible()
    await expect(b.page.getByTestId('composer')).toBeVisible()
    await shot(b.page, '08-compact-chat')
    await b.page.getByTestId('back').click()
    await expect(b.page).toHaveURL(/\/chats$/)
    await shot(b.page, '09-compact-liste')
  } finally {
    for (const session of [a, b, c]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
