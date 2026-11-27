import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

// Wie in den anderen Chat-Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

/** Legt Screenshots für die Sichtprüfung ab, wenn CHAT_SHOTS gesetzt ist. */
async function shot(page: Page, name: string) {
  if (process.env.CHAT_SHOTS)
    await page.screenshot({ path: `${process.env.CHAT_SHOTS}/${name}.png` })
}

const composer = (page: Page) => page.getByTestId('composer')
const list = (page: Page) => page.getByTestId('chats-view')

async function openMenuOfRow(page: Page, title: RegExp | string) {
  const row = page.getByRole('link', { name: title }).first()
  await row.click({ button: 'right' })
  return page.getByRole('menu')
}

test('Emoji, Anheften, Archiv und die Rückkehr bei neuen Nachrichten', async ({
  browser,
  request,
}) => {
  // Ein langer Ablauf mit zwei Browsern: Das Standardlimit von 30 Sekunden reicht dafür nicht.
  test.setTimeout(90_000)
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

    // 1. Emoji-Knopf: Auswahl öffnen, in der Mitte des Textes einfügen, Auswahl bleibt für mehr offen.
    await composer(a.page).fill('Hallo Welt')
    await composer(a.page).evaluate((el: HTMLTextAreaElement) => el.setSelectionRange(5, 5))
    await a.page.getByTestId('emoji').click()
    await expect(a.page.getByTestId('emoji-picker')).toBeVisible()
    await shot(a.page, 'org-01-emoji')
    await a.page.getByTestId('emoji-😀').click()
    await a.page.getByTestId('emoji-tab-gestures').click()
    await a.page.getByTestId('emoji-👍').click()
    await expect(composer(a.page)).toHaveValue('Hallo😀👍 Welt')
    await a.page.keyboard.press('Escape')
    await expect(a.page.getByTestId('emoji-picker')).toBeHidden()
    await expect(composer(a.page)).toBeFocused()
    await composer(a.page).press('Enter')
    await expect(b.page.getByTestId('message-list').getByText('Hallo😀👍 Welt')).toBeVisible()

    // 2. Eine private Unterhaltung kommt dazu, damit es zwei Chats gibt.
    const startDirect = await request.post('/api/conversations/direct', {
      headers: anna.headers,
      data: { userId: await userIdOf(request, bea.headers) },
    })
    expect(startDirect.ok()).toBe(true)
    await a.page.goto('/chats')
    await expect(list(a.page).getByRole('link')).toHaveCount(2)

    // 3. Anheften: Der private Chat steht danach unter „Angeheftet“ ganz oben.
    const menu = await openMenuOfRow(a.page, /bea/i)
    await shot(a.page, 'org-02-menue')
    await menu.getByTestId('menu-pin').click()
    await expect(a.page.getByTestId('pinned-section')).toContainText('bea')
    await expect(a.page.getByTestId('pinned-section')).toContainText('Angeheftet')
    await expect(a.page.getByRole('status').filter({ hasText: 'Chat angeheftet' })).toBeVisible()
    await shot(a.page, 'org-03-angeheftet')
    // Nach einem Neuladen ist es noch angeheftet (gespeichert, nicht nur angezeigt).
    await a.page.reload()
    await expect(a.page.getByTestId('pinned-section')).toContainText('bea')

    // 4. Archivieren mit Rückgängig.
    // Über den Namen der Gruppe suchen: Die Vorschau („bea: …“) enthält später den Namen der anderen Person.
    const groupRow = a.page.getByRole('link', { name: /Musik & Fotografie/ }).first()
    await groupRow.click({ button: 'right' })
    await a.page.getByRole('menu').getByTestId('menu-archive').click()
    await expect(a.page.getByRole('status').filter({ hasText: 'Chat archiviert' })).toBeVisible()
    await expect(a.page.getByTestId('open-archive')).toContainText('1')
    await a.page.getByRole('button', { name: 'Rückgängig' }).click()
    await expect(a.page.getByTestId('open-archive')).toHaveCount(0)

    await groupRow.click({ button: 'right' })
    await a.page.getByRole('menu').getByTestId('menu-archive').click()
    await expect(a.page.getByTestId('open-archive')).toContainText('1')

    // 5. Das Archiv: Hinweis, der Chat steht dort, und „Aus dem Archiv holen“ bringt ihn zurück.
    await a.page.getByTestId('open-archive').click()
    await expect(a.page.getByTestId('archive-note')).toContainText('kommen zurück')
    await expect(list(a.page).getByRole('link')).toHaveCount(1)
    await shot(a.page, 'org-04-archiv')
    await a.page.getByTestId('close-archive').click()

    // 6. Eine neue Nachricht holt den archivierten Chat live zurück, ohne Neuladen.
    await composer(b.page).fill('Bist du noch da?')
    await composer(b.page).press('Enter')
    await expect(a.page.getByTestId('open-archive')).toHaveCount(0, { timeout: 10_000 })
    await expect(a.page.getByTestId('pinned-section')).toContainText('bea')
    await expect(list(a.page).getByRole('link')).toHaveCount(2)

    // 7. Ein stummgeschalteter Chat bleibt im Archiv und macht das Badge nicht größer.
    await groupRow.click({ button: 'right' })
    await a.page.getByRole('menu').getByTestId('menu-mute').click()
    await groupRow.click({ button: 'right' })
    await a.page.getByRole('menu').getByTestId('menu-archive').click()
    await expect(a.page.getByTestId('open-archive')).toContainText('1')
    await composer(b.page).fill('Noch eine Nachricht')
    await composer(b.page).press('Enter')
    // Der Chat bleibt archiviert. Das ist der Zweck der Stummschaltung.
    await a.page.waitForTimeout(1500)
    await expect(a.page.getByTestId('open-archive')).toContainText('1')
    await expect(a.page.getByTestId('nav-unread')).toHaveCount(0)
    await shot(a.page, 'org-05-stumm-im-archiv')

    // 8. Das Menü im Chat-Kopf (der Weg auf Touch-Geräten): Anheften und Archivieren des offenen Chats.
    await a.page.getByTestId('open-archive').click()
    await list(a.page).getByRole('link').first().click()
    // Das Menü im Kopf des geöffneten Chats, nicht das der Listenzeile.
    await a.page
      .getByRole('region', { name: /^Chat: Musik/ })
      .getByTestId('conversation-menu')
      .click()
    await expect(a.page.getByRole('menu').getByTestId('menu-archive')).toContainText(
      'Aus dem Archiv holen',
    )
    await a.page.getByRole('menu').getByTestId('menu-archive').click()
    await expect(a.page.getByTestId('report-notice')).toHaveText('Chat aus dem Archiv geholt')
  } finally {
    for (const session of [a, b]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})

/** Die Nutzer-ID zu den Kopfzeilen eines Kontos. */
async function userIdOf(request: APIRequestContext, headers: Record<string, string>) {
  const response = await request.get('/api/profile/me', { headers })
  return ((await response.json()) as { userId: string }).userId
}
