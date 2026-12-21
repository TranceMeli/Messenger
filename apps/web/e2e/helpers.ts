import { expect, type APIRequestContext, type Browser, type Page } from '@playwright/test'

export const password = 'Sup3rGeheim-Passwort'

export function uniqueEmail(prefix: string) {
  return `${prefix}-${Date.now()}-${Math.floor(Math.random() * 1000)}@example.test`
}

/** Die Parameter des Links in einer Konto-Mail (Bestätigung oder Zurücksetzen) aus dem lokalen Postfach. */
export async function mailLink(
  request: APIRequestContext,
  email: string,
  kind: 'ConfirmEmail' | 'ResetPassword' = 'ConfirmEmail',
) {
  const res = await request.get('/api/dev/mailbox', { params: { to: email } })
  expect(res.ok()).toBe(true)
  const mails = (await res.json()) as { kind: string; body: string }[]
  const mail = mails.find((m) => m.kind === kind)
  expect(mail, `Keine ${kind}-Mail für ${email}`).toBeTruthy()
  const match = /[?&]userId=([0-9a-fA-F-]{36})&token=([A-Za-z0-9_-]+)/.exec(mail!.body)
  expect(match).toBeTruthy()
  return { userId: match![1]!, token: match![2]! }
}

/** Bestätigt die Adresse eines Kontos über den Link aus dem lokalen Postfach (es gibt keinen Mailserver). */
export async function confirmByMail(request: APIRequestContext, email: string) {
  const link = await mailLink(request, email, 'ConfirmEmail')
  expect((await request.post('/api/auth/confirm-email', { data: link })).ok()).toBe(true)
}

/** Legt ein Konto über die API an, bestätigt die Adresse und meldet es an. Gibt den Access Token zurück. */
export async function registerViaApi(
  request: APIRequestContext,
  email: string,
  displayName: string,
  pass = password,
) {
  const data = {
    email,
    password: pass,
    displayName,
    platform: 'Web',
    deviceIdentifier: `e2e-${email}`,
    deviceName: 'E2E',
  }
  const registered = await request.post('/api/auth/register', { data })
  expect(registered.status()).toBe(202)
  await confirmByMail(request, email)
  const login = await request.post('/api/auth/login', { data })
  expect(login.ok()).toBe(true)
  return ((await login.json()) as { accessToken: string }).accessToken
}

/** Registriert einen neuen Nutzer über die Oberfläche, bestätigt die Adresse im lokalen Postfach und meldet ihn an. Danach steht er im Onboarding. */
export async function register(page: Page, email: string, displayName = 'Testperson') {
  await page.goto('/register')
  await page.getByLabel('Anzeigename').fill(displayName)
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Konto erstellen' }).click()
  await expect(page.getByRole('heading', { name: 'Schau in dein Postfach' })).toBeVisible()
  await confirmByMail(page.request, email)
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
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
  const accessToken = await registerViaApi(request, email, prefix)
  const headers = { Authorization: `Bearer ${accessToken}` }
  expect(
    (await request.put('/api/matching/me/interests', { data: { interestIds }, headers })).ok(),
  ).toBe(true)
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
  const groups = (await (await request.get('/api/groups/mine', { headers })).json()) as {
    id: string
  }[]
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
