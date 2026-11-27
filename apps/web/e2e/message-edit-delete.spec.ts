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

async function write(page: Page, text: string) {
  await composer(page).fill(text)
  await composer(page).press('Enter')
  await expect(list(page).getByText(text, { exact: true })).toBeVisible()
}

/** Öffnet das Menü der Nachricht mit diesem Text und klickt den Eintrag. */
async function useMenu(page: Page, text: string, item: 'menu-edit' | 'menu-delete') {
  const message = list(page).locator('[data-testid^="message-"]').filter({ hasText: text }).first()
  await message.hover()
  await message.getByTestId('message-menu').click()
  await message.getByTestId(item).click()
}

test('Nachrichten bearbeiten und für alle löschen, auch als Moderation, live bei den anderen', async ({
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
  const c = await signInAs(browser, carl.email)

  try {
    // Anna ist als am längsten Wartende die Admin der neuen Gruppe. Alle öffnen denselben Chat.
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

    // 1. Bea korrigiert ihre Nachricht. Anna sieht den neuen Text sofort, mit dem Vermerk „bearbeitet“.
    await write(b.page, 'Treffen um 18 Uhr')
    await expect(list(a.page).getByText('Treffen um 18 Uhr')).toBeVisible()
    await useMenu(b.page, 'Treffen um 18 Uhr', 'menu-edit')
    await expect(b.page.getByTestId('edit-bar')).toContainText('Nachricht bearbeiten')
    await expect(composer(b.page)).toHaveValue('Treffen um 18 Uhr')
    await shot(b.page, 'edit-01-bearbeiten')
    await composer(b.page).fill('Treffen um 19 Uhr')
    await composer(b.page).press('Enter')

    await expect(list(a.page).getByText('Treffen um 19 Uhr')).toBeVisible()
    await expect(list(a.page).getByText('Treffen um 18 Uhr')).toHaveCount(0)
    await shot(a.page, 'edit-02-bearbeitet-bei-anna')
    await expect(list(a.page).getByTestId('edited-mark')).toHaveText('bearbeitet')
    await expect(list(b.page).getByTestId('edited-mark')).toHaveText('bearbeitet')
    await expect(b.page.getByTestId('edit-bar')).toBeHidden()

    // 2. Esc bricht das Bearbeiten ab und gibt das Eingabefeld zurück.
    await composer(b.page).fill('Halb fertiger Entwurf')
    await useMenu(b.page, 'Treffen um 19 Uhr', 'menu-edit')
    await expect(composer(b.page)).toHaveValue('Treffen um 19 Uhr')
    await composer(b.page).press('Escape')
    await expect(b.page.getByTestId('edit-bar')).toBeHidden()
    await expect(composer(b.page)).toHaveValue('Halb fertiger Entwurf')
    await composer(b.page).fill('')

    // 3. Bea löscht eine Nachricht für alle. Nach Rückfrage steht bei allen der Platzhalter, der Text ist weg.
    await write(b.page, 'Das war ein Versehen')
    await expect(list(c.page).getByText('Das war ein Versehen')).toBeVisible()
    await useMenu(b.page, 'Das war ein Versehen', 'menu-delete')
    await expect(b.page.getByRole('dialog')).toContainText('Für alle löschen?')
    await b.page.getByTestId('confirm-delete').click()

    await expect(list(b.page).getByTestId('deleted-message').first()).toHaveText(
      'Du hast diese Nachricht gelöscht',
    )
    await expect(list(c.page).getByTestId('deleted-message').first()).toHaveText(
      'Diese Nachricht wurde gelöscht',
    )
    await expect(list(a.page).getByText('Das war ein Versehen')).toHaveCount(0)
    await expect(list(c.page).getByText('Das war ein Versehen')).toHaveCount(0)

    // 4. Ordentliche Mitglieder können fremde Nachrichten nicht löschen.
    await write(c.page, 'Unpassender Spruch')
    const carlsMessageForBea = list(b.page)
      .locator('[data-testid^="message-"]')
      .filter({ hasText: 'Unpassender Spruch' })
    await expect(carlsMessageForBea).toBeVisible()
    await carlsMessageForBea.hover()
    await carlsMessageForBea.getByTestId('message-menu').click()
    await expect(carlsMessageForBea.getByTestId('menu-report')).toBeVisible()
    await expect(carlsMessageForBea.getByTestId('menu-delete')).toHaveCount(0)
    await b.page.keyboard.press('Escape')

    // 5. Die Admin löscht sie als Moderation. Carl sieht, dass es die Moderation war.
    const carlsMessageForAnna = list(a.page)
      .locator('[data-testid^="message-"]')
      .filter({ hasText: 'Unpassender Spruch' })
    await expect(carlsMessageForAnna).toBeVisible()
    await carlsMessageForAnna.hover()
    await carlsMessageForAnna.getByTestId('message-menu').click()
    await shot(a.page, 'edit-03-menue-moderation')
    await carlsMessageForAnna.getByTestId('menu-delete').click()
    await expect(a.page.getByRole('dialog')).toContainText('Als Moderation löschen?')
    await a.page.getByTestId('confirm-delete').click()

    await expect(
      list(c.page).getByText('Diese Nachricht wurde von der Moderation gelöscht'),
    ).toBeVisible()
    await expect(
      list(b.page).getByText('Diese Nachricht wurde von der Moderation gelöscht'),
    ).toBeVisible()
    await expect(list(c.page).getByText('Unpassender Spruch')).toHaveCount(0)
    await shot(c.page, 'edit-04-platzhalter')

    // 6. Gelöschtes bleibt nach dem Neuladen gelöscht, und die Chat-Liste verrät keinen Text.
    await c.page.reload()
    await expect(
      list(c.page).getByText('Diese Nachricht wurde von der Moderation gelöscht'),
    ).toBeVisible()
    await expect(list(c.page).getByText('Unpassender Spruch')).toHaveCount(0)
    await expect(c.page.getByTestId('chats-view')).toContainText(
      'Nachricht von der Moderation gelöscht',
    )
  } finally {
    for (const session of [a, b, c]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})
