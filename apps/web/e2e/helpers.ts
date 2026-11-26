import { expect, type APIRequestContext, type Browser, type Page } from '@playwright/test'

export const password = 'Sup3rGeheim-Passwort'

export function uniqueEmail(prefix: string) {
  return `${prefix}-${Date.now()}-${Math.floor(Math.random() * 1000)}@example.test`
}

/** Registriert einen neuen Nutzer über die Oberfläche. Danach steht der Nutzer im Onboarding. */
export async function register(page: Page, email: string, displayName = 'Testperson') {
  await page.goto('/register')
  await page.getByLabel('Anzeigename').fill(displayName)
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Konto erstellen' }).click()
}

/** Wählt im ersten Onboarding-Schritt die genannten Interessen. */
export async function chooseInterests(page: Page, names: string[]) {
  for (const name of names) {
    await page.getByRole('button', { name, exact: true }).click()
  }
}

/** Geht das Onboarding mit drei Interessen und den Standardwerten durch. */
export async function finishOnboarding(page: Page) {
  await expect(page.getByRole('heading', { name: 'Was begeistert dich?' })).toBeVisible()
  await chooseInterests(page, ['Zeichnen', 'Programmierung', 'Gaming'])
  await page.getByRole('button', { name: 'Weiter' }).click()
  await page.getByRole('button', { name: 'Überspringen' }).click()
  await page.getByRole('button', { name: /Mit Standardwerten/ }).click()
  await expect(page.getByTestId('matching-status')).toBeVisible()
}

/**
 * Legt über die API einen Nutzer mit abgeschlossenem Onboarding an, der auf eine Gruppe wartet.
 * Gibt Anmeldedaten und die Kopfzeilen für weitere Aufrufe in dessen Namen zurück.
 */
export async function createWaitingAccount(
  request: APIRequestContext,
  prefix: string,
  interestIds: number[],
) {
  const email = uniqueEmail(prefix)
  const registered = await request.post('/api/auth/register', {
    data: {
      email,
      password,
      displayName: prefix,
      platform: 'Web',
      deviceIdentifier: `e2e-${email}`,
      deviceName: 'E2E',
    },
  })
  expect(registered.ok()).toBe(true)
  const { accessToken } = (await registered.json()) as { accessToken: string }
  const headers = { Authorization: `Bearer ${accessToken}` }
  expect((await request.put('/api/matching/me/interests', { data: { interestIds }, headers })).ok()).toBe(true)
  expect((await request.post('/api/matching/me/onboarding/complete', { headers })).ok()).toBe(true)
  return { email, headers }
}

/** Wie `createWaitingAccount`, gibt aber nur die Kopfzeilen zurück. */
export async function createWaitingUser(
  request: APIRequestContext,
  prefix: string,
  interestIds: number[],
) {
  return (await createWaitingAccount(request, prefix, interestIds)).headers
}

/** Schaltet Zuordnungen für den Nutzer ab und lässt ihn alle Gruppen verlassen, damit er andere Tests nicht beeinflusst. */
export async function retireUser(request: APIRequestContext, headers: Record<string, string>) {
  const profile = (await (await request.get('/api/matching/me', { headers })).json()) as {
    preferences: Record<string, unknown>
  }
  await request.put('/api/matching/me/preferences', {
    headers,
    data: { ...profile.preferences, allowAssignments: false },
  })
  const groups = (await (await request.get('/api/groups/mine', { headers })).json()) as { id: string }[]
  for (const group of groups) await request.post(`/api/groups/${group.id}/leave`, { headers })
}

/** Meldet eine Person in einem frischen Browser-Kontext an, so wie sie selbst die Seite sähe. */
export async function signInAs(browser: Browser, email: string) {
  const baseURL = `http://localhost:${process.env.E2E_WEB_PORT ?? '5173'}`
  const context = await browser.newContext({ baseURL, locale: 'de-DE' })
  const page = await context.newPage()
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  // Erst weiterarbeiten, wenn die Anmeldung durch ist. Sonst unterbricht ein sofortiger Seitenwechsel sie.
  await page.waitForURL((url) => !url.pathname.startsWith('/login'))
  return { context, page }
}
