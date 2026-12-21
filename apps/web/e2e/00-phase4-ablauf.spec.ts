import { expect, test } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

// Läuft als erste Datei (Präfix 00), solange der Matching-Pool noch leer ist. Eigene Interessen und Aufräumen am Ende
// halten ihn auch für die anderen Tests sauber.
const INTEREST_IDS = [2, 4, 5]

test('Gesamtablauf Phase 4: Rolle vergeben, melden, entscheiden, Hinweis, Admin geht, Nachfolge', async ({
  browser,
  request,
}) => {
  // Langer Durchgang mit vielen Anmeldungen: 30 s Standardzeit sind auf einem langsameren Rechner zu knapp.
  test.setTimeout(90_000)
  // Reihenfolge des Wartens bestimmt den Admin: anna wird Admin, bea Moderatorin (per Oberfläche), carl meldet, dora wird gemeldet.
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]

  const admin = await signInAs(browser, anna.email)
  await expect(admin.page.getByTestId('group-summary')).toBeVisible({ timeout: 20_000 })
  const groups = (await (await request.get('/api/groups/mine', { headers: anna.headers })).json()) as { id: string }[]
  const detailUrl = `/groups/${groups[0]!.id}`

  // 1. Der Admin ernennt bea zur Moderatorin.
  await admin.page.goto(detailUrl)
  const member = (name: string) => admin.page.getByTestId('members').getByRole('listitem').filter({ hasText: name })
  await member('bea').getByTestId('promote').click()
  await expect(admin.page.getByText('bea ist jetzt Moderator.')).toBeVisible()

  // 2. carl meldet dora über die Oberfläche.
  const reporter = await signInAs(browser, carl.email)
  await reporter.page.goto(detailUrl)
  await expect(reporter.page.getByTestId('reports-link')).toHaveCount(0)
  await reporter.page.getByRole('button', { name: 'dora melden' }).click()
  await reporter.page.getByLabel('Belästigung oder Beleidigung').check()
  await reporter.page.getByRole('dialog').getByRole('textbox').fill('Beleidigt andere.')
  await reporter.page.getByTestId('report-send').click()
  await expect(reporter.page.getByTestId('reported-note')).toHaveText('Gemeldet')

  // 3. Die Moderatorin bea sieht die Meldung und verwarnt dora.
  const moderator = await signInAs(browser, bea.email)
  await moderator.page.goto(detailUrl)
  await moderator.page.getByTestId('reports-link').click()
  const report = moderator.page.getByTestId('open-reports').getByRole('listitem').filter({ hasText: 'dora' })
  await expect(report).toContainText('Gemeldet von carl')
  await report.getByTestId('warn').click()
  await moderator.page.getByTestId('decision-confirm').click()
  await expect(moderator.page.getByText('dora wurde verwarnt.')).toBeVisible()

  // 4. dora sieht nur die Entscheidung, nicht wer gemeldet hat.
  const warned = await signInAs(browser, dora.email)
  const notice = warned.page.getByTestId('notice-Warning')
  await expect(notice).toContainText('verwarnt')
  await expect(warned.page.locator('body')).not.toContainText(/\bcarl\b/)
  await notice.getByRole('button', { name: 'Verstanden' }).click()
  await expect(notice).toHaveCount(0)

  // 5. Der Admin verlässt die Gruppe. Sie bleibt mit drei Mitgliedern bestehen.
  await admin.page.goto('/groups')
  await admin.page.getByTestId('leave-button').click()
  await expect(admin.page.getByRole('dialog')).toContainText('Admin-Rolle geht an einen Moderator')
  await admin.page.getByTestId('leave-confirm').click()
  await expect(admin.page.getByTestId('matching-status')).toBeVisible()

  // 6. Die Moderatorin ist jetzt Admin und sieht den Austritt in der Mitgliederliste.
  await moderator.page.goto(detailUrl)
  await expect(moderator.page.getByTestId('members').getByRole('listitem')).toHaveCount(3)
  await expect(moderator.page.getByTestId('members').getByRole('listitem').first()).toContainText('bea (Du)')
  await expect(moderator.page.getByTestId('members').getByRole('listitem').first()).toContainText('Admin')
  await expect(moderator.page.getByTestId('edit-info')).toBeVisible()

  // 7. Wer ausgetreten ist, bekommt die Gruppe auch nach mehreren Job-Läufen nicht zurück.
  await admin.page.waitForTimeout(6_000)
  await admin.page.reload()
  await expect(admin.page.getByTestId('matching-status')).toBeVisible()

  for (const session of [admin, reporter, moderator, warned]) await session.context.close()
  for (const account of accounts) await retireUser(request, account.headers)
})
