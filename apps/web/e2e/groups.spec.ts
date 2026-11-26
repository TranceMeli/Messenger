import { expect, test, type APIRequestContext } from '@playwright/test'
import { chooseInterests, password, register, uniqueEmail } from './helpers'

// Diese Interessen kommen in keinem anderen Test vor. Dadurch bleibt der Matching-Pool dieses Tests unter sich.
const INTERESTS = ['Wissenschaft', 'Filme und Serien', 'Bücher']
const INTEREST_IDS = [8, 11, 12]

async function createWaitingUser(request: APIRequestContext, number: number) {
  const email = uniqueEmail(`mitglied${number}`)
  const registered = await request.post('/api/auth/register', {
    data: {
      email,
      password,
      displayName: `Mitglied ${number}`,
      platform: 'Web',
      deviceIdentifier: `e2e-${email}`,
      deviceName: 'E2E',
    },
  })
  expect(registered.ok()).toBe(true)
  const { accessToken } = (await registered.json()) as { accessToken: string }
  const headers = { Authorization: `Bearer ${accessToken}` }
  expect(
    (await request.put('/api/matching/me/interests', { data: { interestIds: INTEREST_IDS }, headers })).ok(),
  ).toBe(true)
  expect((await request.post('/api/matching/me/onboarding/complete', { headers })).ok()).toBe(true)
}

test('Stummschalten mit Rückgängig, Verlassen mit Rückfrage, und keine erneute Zuordnung', async ({
  page,
  request,
}) => {
  for (const number of [1, 2, 3]) await createWaitingUser(request, number)

  await register(page, uniqueEmail('verlassen'), 'Verlassen-Test')
  await chooseInterests(page, INTERESTS)
  await page.getByRole('button', { name: 'Weiter' }).click()
  await page.getByRole('button', { name: 'Überspringen' }).click()
  await page.getByRole('button', { name: /Mit Standardwerten/ }).click()
  await expect(page.getByTestId('group-summary')).toBeVisible({ timeout: 20_000 })
  await page.getByRole('link', { name: 'Gruppen', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Stummschalten' })).toBeVisible()

  // Stummschalten: sofort sichtbar (mit Text, nicht nur Farbe), Hinweis bietet „Rückgängig“ an.
  await page.getByRole('button', { name: 'Stummschalten' }).click()
  await expect(page.getByTestId('muted-note')).toContainText('Stummgeschaltet')
  await expect(page.getByRole('status').filter({ hasText: 'stummgeschaltet' })).toBeVisible()
  await page.getByRole('button', { name: 'Rückgängig' }).click()
  await expect(page.getByTestId('muted-note')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Stummschalten' })).toBeVisible()

  // Stummschaltung bleibt nach dem Neuladen erhalten, weil sie auf dem Server liegt.
  await page.getByRole('button', { name: 'Stummschalten' }).click()
  await expect(page.getByTestId('muted-note')).toBeVisible()
  await page.reload()
  await expect(page.getByTestId('muted-note')).toBeVisible()

  // Verlassen: Rückfrage mit Folgen, Abbrechen ändert nichts, Esc schließt ebenfalls.
  await page.getByTestId('leave-button').click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toContainText('verlassen?')
  await expect(dialog).toContainText('nicht wieder automatisch zugeordnet')
  await expect(page.getByTestId('leave-cancel')).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)
  await expect(page.getByTestId('leave-button')).toBeFocused()
  await expect(page.getByTestId('muted-note')).toBeVisible()

  await page.getByTestId('leave-button').click()
  await page.getByTestId('leave-confirm').click()

  // Danach wartet man wieder, und die verlassene Gruppe kommt auch nach mehreren Job-Läufen nicht zurück.
  await expect(page.getByTestId('matching-status')).toBeVisible()
  await expect(page.getByRole('status').filter({ hasText: 'verlassen' })).toBeVisible()
  await page.waitForTimeout(7_000)
  await expect(page.getByTestId('matching-status')).toBeVisible()
  await page.reload()
  await expect(page.getByTestId('matching-status')).toBeVisible()
  await expect(page.getByTestId('mute-button')).toHaveCount(0)
})
