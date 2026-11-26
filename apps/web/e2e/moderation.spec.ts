import { expect, test } from '@playwright/test'
import { createWaitingAccount, password, retireUser, signInAs } from './helpers'

// Wie in den anderen Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

test('Moderation: Meldung ansehen, verwarnen, entfernen, Hinweise für Betroffene', async ({
  page,
  request,
  browser,
}) => {
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)

  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(anna.email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByTestId('group-summary')).toBeVisible({ timeout: 20_000 })

  const groups = (await (await request.get('/api/groups/mine', { headers: anna.headers })).json()) as { id: string }[]
  const groupId = groups[0]!.id
  const carlId = ((await (await request.get('/api/profile/me', { headers: carl.headers })).json()) as { userId: string }).userId
  const doraId = ((await (await request.get('/api/profile/me', { headers: dora.headers })).json()) as { userId: string }).userId

  // Bea meldet Carl und Dora über die API. Anna ist Admin und sieht beide Meldungen.
  for (const [target, reason] of [[carlId, 'Harassment'], [doraId, 'Spam']] as const) {
    const sent = await request.post(`/api/groups/${groupId}/members/${target}/report`, {
      headers: bea.headers,
      data: { reason, details: target === carlId ? 'Beleidigt andere.' : 'Verschickt Werbung.' },
    })
    expect(sent.status()).toBe(204)
  }

  // Normale Mitglieder haben weder Link noch Zugriff.
  expect((await request.get(`/api/groups/${groupId}/reports`, { headers: bea.headers })).status()).toBe(403)

  await page.goto(`/groups/${groupId}`)
  await page.getByTestId('reports-link').click()
  await expect(page.getByRole('heading', { name: 'Meldungen' })).toBeVisible()
  const carlReport = page.getByTestId('open-reports').getByRole('listitem').filter({ hasText: 'carl' })
  await expect(carlReport).toContainText('Gemeldet von bea')
  await expect(carlReport).toContainText('Beleidigt andere.')

  // Verwarnen: Rückfrage mit Folgen, danach ist die Meldung entschieden.
  await carlReport.getByTestId('warn').click()
  await expect(page.getByRole('dialog')).toContainText('Wer gemeldet hat und was geschrieben wurde, bleibt verborgen')
  await page.getByRole('dialog').getByRole('textbox').fill('Erste Verwarnung')
  await page.getByTestId('decision-confirm').click()
  await expect(page.getByText('carl wurde verwarnt.')).toBeVisible()
  await expect(page.getByTestId('open-reports').getByRole('listitem')).toHaveCount(1)
  await expect(page.getByTestId('decided-reports')).toContainText('carl')

  // Carl sieht den Hinweis, aber weder Melder noch Text.
  const carlSession = await signInAs(browser, carl.email)
  const warning = carlSession.page.getByTestId('notice-Warning')
  await expect(warning).toBeVisible()
  await expect(warning).toContainText('verwarnt')
  await expect(carlSession.page.locator('body')).not.toContainText(/\bbea\b/)
  await expect(carlSession.page.locator('body')).not.toContainText('Beleidigt')
  await warning.getByRole('button', { name: 'Verstanden' }).click()
  await expect(warning).toHaveCount(0)
  await carlSession.page.reload()
  await expect(carlSession.page.getByTestId('notice-Warning')).toHaveCount(0)
  await carlSession.context.close()

  // Entfernen: Dora verliert den Zugang und sieht einen Hinweis.
  await page.getByTestId('remove').click()
  await expect(page.getByRole('dialog')).toContainText('nie wieder automatisch zugeordnet')
  await page.getByTestId('decision-confirm').click()
  await expect(page.getByText('dora wurde aus der Gruppe entfernt.')).toBeVisible()
  await expect(page.getByTestId('no-open')).toBeVisible()

  const doraSession = await signInAs(browser, dora.email)
  await expect(doraSession.page.getByTestId('notice-Removal')).toContainText('entfernt')
  await expect(doraSession.page.locator('body')).not.toContainText('Verschickt Werbung')
  await doraSession.page.getByRole('link', { name: 'Gruppen', exact: true }).click()
  await expect(doraSession.page.getByTestId('matching-status')).toBeVisible()
  expect((await request.get(`/api/groups/${groupId}`, { headers: dora.headers })).status()).toBe(404)
  await doraSession.context.close()

  // Aufräumen.
  for (const account of [anna, bea, carl, dora]) await retireUser(request, account.headers)
})
