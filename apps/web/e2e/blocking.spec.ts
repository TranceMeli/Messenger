import { expect, test } from '@playwright/test'
import { createWaitingAccount, password, retireUser } from './helpers'

// Wie in den anderen Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

test('Mitglieder blockieren und melden, doppelte Meldung wird abgelehnt, Blockade lässt sich aufheben', async ({
  page,
  request,
}) => {
  // Die getestete Person wartet zuerst und wird Admin. Sie meldet sich über die Oberfläche an.
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const others = []
  for (const name of ['bea', 'carl', 'dora']) others.push(await createWaitingAccount(request, name, INTEREST_IDS))

  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(anna.email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByTestId('group-summary')).toBeVisible({ timeout: 20_000 })
  await page.getByRole('link', { name: 'Gruppen', exact: true }).click()
  await page.getByTestId('details-link').click()
  await expect(page.getByTestId('members').getByRole('listitem')).toHaveCount(4)

  const member = (name: string) => page.getByTestId('members').getByRole('listitem').filter({ hasText: name })
  // Für sich selbst gibt es keine Knöpfe.
  await expect(member('anna').getByRole('button', { name: /melden|blockieren/ })).toHaveCount(0)

  // Blockieren mit Rückfrage. Abbrechen ändert nichts.
  await member('bea').getByRole('button', { name: 'bea blockieren' }).click()
  await expect(page.getByRole('dialog')).toContainText('nie derselben Gruppe')
  await page.getByTestId('block-cancel').click()
  await expect(member('bea').getByTestId('blocked-note')).toHaveCount(0)
  await member('bea').getByRole('button', { name: 'bea blockieren' }).click()
  await page.getByTestId('block-confirm').click()
  await expect(page.getByText('bea ist blockiert.')).toBeVisible()
  await expect(member('bea').getByTestId('blocked-note')).toHaveText('Blockiert')

  // Melden: ohne Grund keine Meldung, mit Grund geht sie raus.
  await member('carl').getByRole('button', { name: 'carl melden' }).click()
  await page.getByTestId('report-send').click()
  await expect(page.getByRole('dialog')).toContainText('Bitte wähle einen Grund aus.')
  await page.getByLabel('Belästigung oder Beleidigung').check()
  await page.getByRole('dialog').getByRole('textbox').fill('Beleidigt andere im Chat.')
  await page.getByTestId('report-send').click()
  await expect(page.getByText(/Deine Meldung zu carl ist bei den Moderatoren angekommen/)).toBeVisible()
  await expect(member('carl').getByTestId('reported-note')).toHaveText('Gemeldet')

  // Nach dem Neuladen gibt es den Knopf wieder. Eine zweite Meldung zum selben Fall lehnt der Server ab.
  await page.reload()
  await member('carl').getByRole('button', { name: 'carl melden' }).click()
  await page.getByLabel('Spam oder Werbung').check()
  await page.getByTestId('report-send').click()
  await expect(page.getByRole('dialog')).toContainText('bereits gemeldet')
  await page.getByTestId('report-cancel').click()

  // Blockierte Personen: sichtbar unter „Geräte“, Blockade aufheben.
  await page.getByRole('link', { name: 'Geräte', exact: true }).click()
  const blocked = page.getByTestId('blocked-people')
  await expect(blocked).toContainText('bea')
  await expect(blocked).not.toContainText('carl')
  await blocked.getByRole('button', { name: 'Blockade für bea aufheben' }).click()
  await expect(page.getByTestId('no-blocked')).toBeVisible()

  // Aufräumen.
  for (const account of [anna, ...others]) await retireUser(request, account.headers)
})
