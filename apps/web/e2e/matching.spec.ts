import { expect, test, type APIRequestContext } from '@playwright/test'
import { chooseInterests, password, register, uniqueEmail } from './helpers'

// Diese Interessen kommen in keinem anderen Test vor. Dadurch bleibt der Matching-Pool dieses Tests unter sich.
const LEISURE = ['Sport', 'Kochen', 'Reisen']
const LEISURE_IDS = [13, 14, 15]

/** Legt einen wartenden Nutzer direkt über die API an, damit die Gruppe nicht vier Browser-Durchläufe braucht. */
async function createWaitingUser(request: APIRequestContext, number: number) {
  const email = uniqueEmail(`helfer${number}`)
  const registered = await request.post('/api/auth/register', {
    data: {
      email,
      password,
      displayName: `Helfer ${number}`,
      platform: 'Web',
      deviceIdentifier: `e2e-${email}`,
      deviceName: 'E2E',
    },
  })
  expect(registered.ok()).toBe(true)
  const { accessToken } = (await registered.json()) as { accessToken: string }
  const headers = { Authorization: `Bearer ${accessToken}` }

  const interests = await request.put('/api/matching/me/interests', {
    data: { interestIds: LEISURE_IDS },
    headers,
  })
  expect(interests.ok()).toBe(true)
  const done = await request.post('/api/matching/me/onboarding/complete', { headers })
  expect(done.ok()).toBe(true)
}

test('Mit genug passenden Menschen entsteht automatisch eine Gruppe, samt Begründung', async ({
  page,
  request,
}) => {
  // Drei Menschen warten schon. Mit dem vierten kann die Gruppe entstehen.
  for (const number of [1, 2, 3]) await createWaitingUser(request, number)

  await register(page, uniqueEmail('gruppe'), 'Gruppen-Test')
  await chooseInterests(page, LEISURE)
  await page.getByRole('button', { name: 'Weiter' }).click()
  await page.getByRole('button', { name: 'Überspringen' }).click()
  await page.getByRole('button', { name: /Mit Standardwerten/ }).click()

  // Die Zuordnung erscheint ohne Neuladen, sobald der Hintergrundjob gelaufen ist.
  const summary = page.getByTestId('group-summary')
  await expect(summary).toBeVisible({ timeout: 20_000 })
  await expect(summary).toContainText('Sport & Kochen')
  await expect(page.getByText('Du bist in einer Gruppe.')).toBeVisible()
  await expect(page.getByTestId('matching-status')).toHaveCount(0)

  // „Meine Gruppen“ erklärt, warum der Nutzer dort gelandet ist.
  await page.getByRole('link', { name: 'Gruppen', exact: true }).click()
  await expect(page).toHaveURL(/\/groups/)
  const card = page
    .getByRole('heading', { name: 'Sport & Kochen' })
    .locator('xpath=ancestor::div[contains(@class,"rounded-lg")][1]')
  await expect(page.getByText('4 Mitglieder · Sport')).toBeVisible()
  await expect(card.getByText('Ihr interessiert euch für Sport, Kochen und Reisen.')).toBeVisible()

  // Die Gruppe bleibt nach einem Neuladen bestehen.
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Sport & Kochen' })).toBeVisible()
})
