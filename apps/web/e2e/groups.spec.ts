import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { chooseInterests, register, registerViaApi, uniqueEmail } from './helpers'

// Diese Interessen kommen in keinem anderen Test vor. Dadurch bleibt der Matching-Pool dieses Tests unter sich.
const INTERESTS = ['Wissenschaft', 'Filme und Serien', 'Bücher']
const INTEREST_IDS = [8, 11, 12]

async function createWaitingUser(request: APIRequestContext, number: number) {
  const email = uniqueEmail(`mitglied${number}`)
  const accessToken = await registerViaApi(request, email, `Mitglied ${number}`)
  const headers = { Authorization: `Bearer ${accessToken}` }
  expect(
    (
      await request.put('/api/matching/me/interests', {
        data: { interestIds: INTEREST_IDS },
        headers,
      })
    ).ok(),
  ).toBe(true)
  expect((await request.post('/api/matching/me/onboarding/complete', { headers })).ok()).toBe(true)
}

/** Wartet auf die Antwort des Servers zu genau diesem Umschalten (stumm oder nicht), nicht auf eine ältere. */
function waitForMute(page: Page, muted: boolean) {
  return page
    .waitForResponse((r) => {
      const request = r.request()
      return (
        r.url().includes('/mute') &&
        request.method() === 'PUT' &&
        request.postDataJSON()?.muted === muted
      )
    })
    .then((r) => expect(r.ok()).toBe(true))
}

test('Stummschalten mit Rückgängig, Verlassen mit Rückfrage, und keine erneute Zuordnung', async ({
  page,
  request,
}) => {
  // Langer Durchgang (Matching, Stummschalten, Verlassen): 30 s Standardzeit sind zu knapp.
  test.setTimeout(90_000)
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
  await Promise.all([
    waitForMute(page, false),
    page.getByRole('button', { name: 'Rückgängig' }).click(),
  ])
  await expect(page.getByTestId('muted-note')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Stummschalten' })).toBeVisible()

  // Stummschaltung bleibt nach dem Neuladen erhalten, weil sie auf dem Server liegt.
  // Auf die Antwort des Servers warten: Ein sofortiges Neuladen würde die Anfrage auf schnellen Rechnern abbrechen.
  await Promise.all([
    waitForMute(page, true),
    page.getByRole('button', { name: 'Stummschalten' }).click(),
  ])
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
