import { expect, test, type Page } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

// Wie in den anderen Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

async function shot(page: Page, name: string) {
  if (process.env.CHAT_SHOTS) await page.screenshot({ path: `${process.env.CHAT_SHOTS}/${name}.png` })
}

test('Private Unterhaltung: aus der Mitgliederliste starten, erscheint erst mit der ersten Nachricht, Schreibschutz nach dem Austritt', async ({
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
    await expect(a.page.getByTestId('group-summary')).toBeVisible({ timeout: 25_000 })
    await b.page.goto('/chats')
    await expect(b.page.getByTestId('chats-view').getByRole('link').first()).toBeVisible({ timeout: 25_000 })

    // 1. Anna öffnet die Mitgliederliste und schreibt Bea an. Der Chat ist leer und nennt die gemeinsame Gruppe.
    await a.page.getByRole('link', { name: 'Gruppen', exact: true }).click()
    await a.page.getByTestId('details-link').click()
    await expect(a.page.getByTestId('members').getByRole('listitem')).toHaveCount(4)
    const beaCard = a.page.getByTestId('members').getByRole('listitem').filter({ hasText: 'bea' })
    await beaCard.getByTestId('write-message').click()
    await expect(a.page).toHaveURL(/\/chat\/[0-9a-f-]+$/)
    await expect(a.page.getByTestId('chat-title')).toHaveText('bea')
    await expect(a.page.getByTestId('chat-subtitle')).toContainText('Gemeinsame Gruppe')
    await expect(a.page.getByTestId('shared-group')).toContainText('Ihr kennt euch aus')
    await shot(a.page, 'direkt-01-leer')

    // 2. Bea sieht von dem leeren Chat nichts.
    await b.page.waitForTimeout(1500)
    await expect(b.page.getByTestId('chats-view').getByRole('link', { name: /^anna/ })).toHaveCount(0)

    // 3. Mit Annas erster Nachricht erscheint die Unterhaltung bei Bea in der Liste, ohne Neuladen, mit Zähler.
    await a.page.getByTestId('composer').fill('Hi Bea, schön dass wir in einer Gruppe sind')
    await a.page.getByTestId('composer').press('Enter')
    const row = b.page.getByTestId('chats-view').getByRole('link', { name: /anna/ })
    await expect(row).toBeVisible()
    await expect(row.getByTestId('unread-badge')).toHaveText('1')
    await shot(b.page, 'direkt-02-liste')

    // 4. Bea öffnet sie und antwortet. Anna sieht „Gelesen“ (zwei Haken) und die Antwort sofort.
    await row.click()
    await expect(b.page.getByTestId('message-list').getByText('Hi Bea')).toBeVisible()
    await b.page.getByTestId('composer').fill('Hallo Anna!')
    await b.page.getByTestId('composer').press('Enter')
    await expect(a.page.getByTestId('message-list').getByText('Hallo Anna!')).toBeVisible()
    await expect(a.page.getByTestId('message-1').getByTestId('message-status')).toHaveAttribute('data-status', 'Read')
    // In privaten Chats gibt es kein „Gelesen von n“, nur die Haken.
    await expect(a.page.getByTestId('read-by')).toHaveCount(0)
    await shot(a.page, 'direkt-03-gelesen')

    // 5. Bea verlässt die Gruppe. Beide behalten den Verlauf, können aber nicht mehr schreiben, ohne Grund zu nennen.
    const groups = (await (await request.get('/api/groups/mine', { headers: bea.headers })).json()) as { id: string }[]
    expect((await request.post(`/api/groups/${groups[0]!.id}/leave`, { headers: bea.headers })).status()).toBe(204)
    for (const page of [a.page, b.page]) {
      await expect(page.getByTestId('read-only')).toBeVisible()
      await expect(page.getByTestId('composer')).toHaveCount(0)
      await expect(page.getByTestId('read-only')).not.toContainText(/blockiert/i)
      await expect(page.getByTestId('message-list').getByText('Hi Bea')).toBeVisible()
    }
    await shot(a.page, 'direkt-04-nur-lesen')

    // 6. Auch per Adresse bleibt der Chat für Fremde unsichtbar: Carl kennt die Adresse, sieht aber nichts.
    const c = await signInAs(browser, carl.email)
    await c.page.goto(new URL(a.page.url()).pathname)
    // Je nach Zeitpunkt zeigt die Seite „gibt es nicht“ oder führt gleich zurück zur Liste. Beides verrät nichts.
    await expect(async () => {
      const missing = await c.page.getByTestId('chat-missing').count()
      expect(missing > 0 || /\/chats$/.test(c.page.url())).toBe(true)
    }).toPass()
    await expect(c.page.getByTestId('message-list')).toHaveCount(0)
    await expect(c.page.getByText('Hi Bea')).toHaveCount(0)
    await c.context.close()
  } finally {
    for (const session of [a, b]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
