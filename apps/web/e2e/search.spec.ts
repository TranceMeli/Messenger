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
const searchBox = (page: Page) => page.getByTestId('search-input')

test('Suche: Treffer mit Markierung, Sprung zur Nachricht, Strg+K, Gelöschtes bleibt unauffindbar', async ({
  browser,
  request,
}) => {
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

    // Eine Nachricht, die gesucht wird, und danach so viele andere, dass sie aus dem zuerst geladenen Stück fällt.
    const chatId = chatUrl.split('/').pop()
    const post = (body: string) =>
      request.post(`/api/conversations/${chatId}/messages`, {
        headers: bea.headers,
        data: { clientMessageId: crypto.randomUUID(), body },
      })
    expect((await post('Der Ausflug zum Kaiserstuhl wird großartig')).ok()).toBe(true)
    for (let i = 0; i < 60; i++) expect((await post(`Füllnachricht ${i}`)).ok()).toBe(true)

    // 1. Strg+K fokussiert das Suchfeld, ein Begriff findet die Nachricht, der Treffer ist markiert.
    await a.page.goto('/chats')
    await expect(a.page.getByTestId('chats-view').getByRole('link').first()).toBeVisible()
    await a.page.keyboard.press('Control+k')
    await expect(searchBox(a.page)).toBeFocused()
    await searchBox(a.page).fill('kaiser')
    const hit = a.page.getByTestId('search-messages').getByRole('link').first()
    await expect(hit).toContainText('Kaiserstuhl')
    await expect(hit.locator('mark')).toHaveText('Kaiserstuhl')
    await shot(a.page, 'suche-01-treffer')

    // 2. Ein Klick springt zur Nachricht, auch wenn sie weit oben liegt, und hebt sie hervor.
    await hit.click()
    await expect(a.page).toHaveURL(/\?m=\d+$/)
    const target = a.page.getByTestId('message-list').getByText('Der Ausflug zum Kaiserstuhl')
    await expect(target).toBeVisible({ timeout: 10_000 })
    await expect(target).toBeInViewport()
    await shot(a.page, 'suche-02-sprung')

    // 3. Der Verlauf merkt sich den Begriff, solange der Tab offen ist.
    await a.page.goto('/chats')
    await searchBox(a.page).focus()
    await expect(a.page.getByTestId('recent-searches')).toContainText('kaiser')
    await shot(a.page, 'suche-03-verlauf')

    // 4. Zu kurz, und ohne Treffer: freundliche Hinweise statt Fehler.
    await searchBox(a.page).fill('k')
    await expect(a.page.getByTestId('search-short')).toBeVisible()
    await searchBox(a.page).fill('zzqqxx')
    await expect(a.page.getByTestId('search-empty')).toBeVisible()
    await shot(a.page, 'suche-04-leer')

    // 5. Löscht Bea die Nachricht, findet Anna sie nicht mehr.
    await b.page.goto(`${chatUrl}?m=1`)
    const own = b.page
      .getByTestId('message-list')
      .locator('[data-testid^="message-"]')
      .filter({ hasText: 'Der Ausflug zum Kaiserstuhl' })
      .first()
    await expect(own).toBeVisible({ timeout: 10_000 })
    await own.hover()
    await own.getByTestId('message-menu').click()
    await own.getByTestId('menu-delete').click()
    await b.page.getByTestId('confirm-delete').click()
    await expect(b.page.getByTestId('deleted-message').first()).toBeVisible()
    await searchBox(a.page).fill('kaiserstuhl')
    await expect(a.page.getByTestId('search-empty')).toBeVisible()
  } finally {
    for (const session of [a, b]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
