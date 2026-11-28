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

/** Schaltet um und wartet, bis der Server die Einstellung gespeichert hat. Die Oberfläche zeigt sie schon vorher an. */
async function toggle(page: Page, testId: string) {
  await Promise.all([
    page.waitForResponse(
      (r) => r.url().includes('/api/settings') && r.request().method() === 'PUT',
    ),
    page.getByTestId(testId).getByRole('switch').click(),
  ])
}
/** Der Hinweis „Gelesen von n“ unter der Nachricht mit diesem Text (nur in Gruppen). */
const readBy = (page: Page, text: string) =>
  page
    .getByTestId('message-list')
    .locator('[data-testid^="message-"]')
    .filter({ hasText: text })
    .first()
    .getByTestId('read-by')

test('Einstellungen: Lesebestätigungen und Tippanzeige abschalten wirkt in beide Richtungen', async ({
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

    // 1. Die Seite erreicht man über die Navigation, alles ist an.
    await b.page.getByRole('link', { name: 'Einstellungen' }).click()
    await expect(b.page).toHaveURL(/\/settings$/)
    const receipts = b.page.getByTestId('setting-read-receipts').getByRole('switch')
    const typing = b.page.getByTestId('setting-typing').getByRole('switch')
    await expect(receipts).toHaveAttribute('aria-checked', 'true')
    await expect(typing).toHaveAttribute('aria-checked', 'true')
    await shot(b.page, 'einstellungen-01-vorgabe')

    // Mitteilungen auf diesem Gerät. Ein neuer Test-Browser hat Mitteilungen nicht erlaubt: „Im Browser blockiert“.
    await expect(b.page.getByTestId('push-blocked')).toContainText('Im Browser blockiert')
    await expect(b.page.getByTestId('push-row').getByRole('switch')).toHaveCount(0)
    await shot(b.page, 'einstellungen-04-push-blockiert')
    // Die Zustände „ein“ und „aus“ deckt der Unit-Test ab: Ein Test-Browser kann Mitteilungen weder erlauben noch beim
    // Push-Dienst abonnieren.
    const worker = await b.page.request.get('/sw.js')
    expect(worker.ok()).toBe(true)
    expect(await worker.text()).toContain("addEventListener('push'")

    // 2. Mit Bestätigungen: Bea hat den Chat offen, Anna sieht „Gelesen von 1“ (Carl und Dora sind nicht online).
    await b.page.goto(chatUrl)
    await composer(a.page).fill('Erste Nachricht')
    await composer(a.page).press('Enter')
    await expect(readBy(a.page, 'Erste Nachricht')).toHaveText('Gelesen von 1', { timeout: 15_000 })

    // 3. Bea schaltet Lesebestätigungen ab: Eine neue Nachricht zeigt bei Anna kein „Gelesen von“, obwohl Bea sie sieht.
    await b.page.goto('/settings')
    await toggle(b.page, 'setting-read-receipts')
    await expect(b.page.getByTestId('read-receipts-note')).toContainText('nur „Zugestellt“')
    await shot(b.page, 'einstellungen-02-ohne-bestaetigung')
    await b.page.goto(chatUrl)
    await composer(a.page).fill('Zweite Nachricht')
    await composer(a.page).press('Enter')
    await expect(b.page.getByTestId('message-list').getByText('Zweite Nachricht')).toBeVisible()
    await a.page.waitForTimeout(2500)
    await expect(readBy(a.page, 'Zweite Nachricht')).toHaveCount(0)
    // Bereits Gesendetes bleibt: Die erste Nachricht ist weiter von Bea gelesen.
    await expect(readBy(a.page, 'Erste Nachricht')).toHaveText('Gelesen von 1')

    // 4. Tippanzeige: Bea schaltet sie ab, Anna sieht nicht mehr, dass Bea schreibt.
    await b.page.goto('/settings')
    await toggle(b.page, 'setting-typing')
    await expect(b.page.getByTestId('setting-typing').getByRole('switch')).toHaveAttribute(
      'aria-checked',
      'false',
    )
    await b.page.goto(chatUrl)
    await composer(b.page).pressSequentially('Ich tippe gerade', { delay: 60 })
    await a.page.waitForTimeout(2500)
    await expect(a.page.getByTestId('typing')).toHaveCount(0)
    await composer(b.page).fill('')

    // 5. Die Einstellung bleibt gespeichert (Neuladen) und gilt serverseitig.
    await b.page.goto('/settings')
    await expect(b.page.getByTestId('setting-read-receipts').getByRole('switch')).toHaveAttribute(
      'aria-checked',
      'false',
    )
    await expect(b.page.getByTestId('setting-typing').getByRole('switch')).toHaveAttribute(
      'aria-checked',
      'false',
    )

    // 6. Darstellung: Dunkel merkt sich die Seite.
    await b.page.getByTestId('theme-dark').click()
    await expect(b.page.locator('html')).toHaveAttribute('data-theme', 'dark')
    await shot(b.page, 'einstellungen-03-dunkel')
  } finally {
    for (const session of [a, b]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
