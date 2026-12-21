import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'
import {
  confirmByMail,
  createWaitingAccount,
  password,
  retireUser,
  signInAs,
  uniqueEmail,
} from './helpers'

// Sprachumschaltung (ADR-009): Deutsch und English, im Kopf der Seite und in den Einstellungen, gemerkt im Browser und
// im Profil, damit sie über Geräte hinweg gleich bleibt.
const INTEREST_IDS = [2, 4, 5]

test('Sprache: Umschalten auf der Anmeldeseite wirkt sofort und bleibt nach dem Neuladen', async ({
  page,
}) => {
  await page.goto('/login')
  await expect(page.getByRole('heading', { name: 'Willkommen zurück' })).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('lang', 'de')

  await page.getByTestId('language-switch').selectOption('en')

  await expect(page.getByRole('heading', { name: 'Welcome back' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Log in' })).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('lang', 'en')
  await expect(page).toHaveTitle(/Log in · WeeOo/)

  await page.reload()
  await expect(page.getByRole('heading', { name: 'Welcome back' })).toBeVisible()
  await expect(page.getByTestId('language-switch')).toHaveValue('en')
})

test('Sprache: Die englische Oberfläche hat keine Barrierefreiheitsfehler (axe, WCAG 2.1 A/AA)', async ({
  page,
}) => {
  await page.goto('/login')
  await page.getByTestId('language-switch').selectOption('en')
  for (const path of ['/login', '/register']) {
    await page.goto(path)
    await expect(page.locator('html')).toHaveAttribute('lang', 'en')
    const result = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
      .analyze()
    expect(result.violations.map((v) => `${path}: ${v.id}`)).toEqual([])
  }
})

test('Sprache: Ein Browser mit englischer Sprache startet auf Englisch', async ({ browser }) => {
  const context = await browser.newContext({
    baseURL: `http://localhost:${process.env.E2E_WEB_PORT ?? '5173'}`,
    locale: 'en-GB',
  })
  const page = await context.newPage()
  try {
    await page.goto('/login')
    await expect(page.getByRole('heading', { name: 'Welcome back' })).toBeVisible()
    await expect(page.getByLabel('Email')).toBeVisible()
  } finally {
    await context.close()
  }
})

test('Sprache: Fehlermeldungen kommen in der gewählten Sprache vom Server', async ({ page }) => {
  await page.goto('/login')
  await page.getByTestId('language-switch').selectOption('en')
  await page.getByLabel('Email').fill(uniqueEmail('unbekannt'))
  await page.getByLabel('Password').fill(password)

  await page.getByRole('button', { name: 'Log in' }).click()

  await expect(page.getByText('Email or password is incorrect.')).toBeVisible()

  await page.getByTestId('language-switch').selectOption('de')
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByText('E-Mail oder Passwort ist falsch.')).toBeVisible()
})

test('Sprache: Wer sich auf Englisch registriert, bleibt auf Englisch (Oberfläche, Katalog, Profil)', async ({
  browser,
  page,
  request,
}) => {
  test.setTimeout(90_000)
  const email = uniqueEmail('english')
  await page.goto('/register')
  await page.getByTestId('language-switch').selectOption('en')
  await page.getByLabel('Display name').fill('Emma')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Create account' }).click()

  // Die Seite „Postfach prüfen“ und die Mail im lokalen Postfach sind englisch.
  await expect(page.getByRole('heading', { name: 'Check your mailbox' })).toBeVisible()
  await confirmByMail(page.request, email)
  await page.goto('/login')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.getByRole('button', { name: 'Log in' }).click()

  // Onboarding mit übersetztem Katalog.
  await expect(page.getByRole('heading', { name: 'What excites you?' })).toBeVisible()
  for (const name of ['Drawing', 'Programming', 'Gaming'])
    await page.getByRole('button', { name, exact: true }).click()
  await page.getByRole('button', { name: 'Next' }).click()
  await expect(page.getByRole('heading', { name: 'What would you like to do here?' })).toBeVisible()
  await expect(page.getByText('Meet new people')).toBeVisible()
  await page.getByRole('button', { name: 'Skip' }).click()
  await page.getByRole('button', { name: /Continue with defaults/ }).click()
  await expect(page.getByTestId('matching-status')).toBeVisible()
  await expect(page.getByText('Searching')).toBeVisible()
  await expect(page.getByRole('navigation', { name: 'Main navigation' })).toBeVisible()

  // Das Profil hat die Sprache übernommen: Ein anderer Browser, der nur Deutsch kennt, zeigt nach der Anmeldung English.
  const other = await browser.newContext({
    baseURL: `http://localhost:${process.env.E2E_WEB_PORT ?? '5173'}`,
    locale: 'de-DE',
  })
  const otherPage = await other.newPage()
  try {
    await otherPage.goto('/login')
    await expect(otherPage.getByRole('heading', { name: 'Willkommen zurück' })).toBeVisible()
    await otherPage.getByLabel('E-Mail').fill(email)
    await otherPage.getByLabel('Passwort').fill(password)
    await otherPage.getByRole('button', { name: 'Anmelden' }).click()
    await expect(otherPage.getByRole('navigation', { name: 'Main navigation' })).toBeVisible()
    await expect(otherPage.getByRole('heading', { name: /Hello Emma!/ })).toBeVisible()
  } finally {
    await other.close()
    // Wer sich im Test registriert hat, wartet sonst im Matching-Pool und stört andere Tests.
    const login = await request.post('/api/auth/login', {
      data: {
        email,
        password,
        platform: 'Web',
        deviceIdentifier: `e2e-${email}`,
        deviceName: 'E2E',
      },
    })
    const { accessToken } = (await login.json()) as { accessToken: string }
    await retireUser(request, { Authorization: `Bearer ${accessToken}` })
  }
})

test('Sprache: Einstellungen schalten um, speichern im Profil und übersetzen auch Zeiten und Zuordnungsgründe', async ({
  browser,
  request,
}) => {
  test.setTimeout(120_000)
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]

  const a = await signInAs(browser, anna.email)
  try {
    await a.page.goto('/settings')
    await expect(a.page.getByRole('heading', { name: 'Sprache' })).toBeVisible()
    await expect(a.page.getByTestId('language-de')).toHaveAttribute('aria-pressed', 'true')

    await a.page.getByTestId('language-en').click()

    await expect(a.page.getByRole('heading', { name: 'Settings' })).toBeVisible()
    await expect(a.page.getByRole('heading', { name: 'Language' })).toBeVisible()
    await expect(a.page.getByTestId('language-en')).toHaveAttribute('aria-pressed', 'true')
    await expect(a.page.getByRole('link', { name: 'Devices', exact: true })).toBeVisible()

    // Gruppen, Zuordnungsgründe und die Gruppe selbst auf Englisch.
    await a.page.goto('/groups')
    await expect(a.page.getByRole('heading', { name: 'My groups' })).toBeVisible()
    await expect(a.page.getByText('Why you are here')).toBeVisible({ timeout: 30_000 })
    await expect(a.page.getByText(/You are both interested in/)).toBeVisible()

    // Chats: Zeit der Liste und Oberflächentexte.
    await a.page.goto('/chats')
    await expect(a.page.getByRole('heading', { name: 'Chats', exact: true })).toBeVisible()
    await expect(a.page.getByRole('group', { name: 'Filter' })).toBeVisible()
    await expect(a.page.getByRole('button', { name: /^Unread/ })).toBeVisible()
    await a.page.getByTestId('chats-view').getByRole('link').first().click()
    await expect(a.page.getByPlaceholder('Write a message')).toBeVisible()
    await expect(a.page.getByText(/Write the first message|No messages yet/).first()).toBeVisible()

    // Zurück auf Deutsch, auch nach dem Neuladen.
    await a.page.goto('/settings')
    await a.page.getByTestId('language-de').click()
    await expect(a.page.getByRole('heading', { name: 'Einstellungen' })).toBeVisible()
    await a.page.reload()
    await expect(a.page.getByRole('heading', { name: 'Einstellungen' })).toBeVisible()
  } finally {
    await a.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})

test('Sprache: Das Profil zeigt dieselbe Sprache wie die Einstellungen', async ({
  browser,
  request,
}) => {
  const account = await createWaitingAccount(request, 'profil', INTEREST_IDS)
  const a = await signInAs(browser, account.email)
  try {
    await a.page.goto('/profile')
    await expect(a.page.locator('#language')).toHaveValue('de')

    await a.page.locator('#language').selectOption('en')
    await a.page.getByRole('button', { name: 'Speichern' }).click()

    await expect(a.page.getByRole('heading', { name: 'Your profile' })).toBeVisible()
    await expect(a.page.getByText('Your profile has been saved.')).toBeVisible()
    await expect(a.page.getByTestId('language-switch')).toHaveValue('en')
  } finally {
    await a.context.close()
    await retireUser(request, account.headers)
  }
})
