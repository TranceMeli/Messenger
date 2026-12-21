import AxeBuilder from '@axe-core/playwright'
import { expect, test, type APIRequestContext } from '@playwright/test'
import {
  confirmByMail,
  createWaitingAccount,
  mailLink,
  password,
  registerViaApi,
  retireUser,
  uniqueEmail,
} from './helpers'

// Konten ohne Mailserver (ADR-010): Bestätigung der Adresse, Passwort vergessen und zurücksetzen über das lokale Postfach,
// dazu das Moderationsteam der App. Die Adresse des Teams steht in playwright.config.ts.
const TEAM_EMAIL = 'app-team@example.test'
const INTEREST_IDS = [2, 4, 5]
const NEW_PASSWORD = 'Neues-Passwort-2026'

async function pending(request: APIRequestContext, email: string) {
  const res = await request.post('/api/auth/register', {
    data: {
      email,
      password,
      displayName: 'Offen',
      platform: 'Web',
      deviceIdentifier: `e2e-${email}`,
      deviceName: 'E2E',
    },
  })
  expect(res.status()).toBe(202)
}

test('Konto: Registrierung, Mail im lokalen Postfach, Bestätigung und Anmeldung', async ({
  page,
}) => {
  const email = uniqueEmail('neu')
  await page.goto('/register')
  await page.getByLabel('Anzeigename').fill('Neu')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Konto erstellen' }).click()

  // Noch keine Sitzung: Die Seite führt zum Postfach, es gibt keinen Mailserver.
  await expect(page.getByRole('heading', { name: 'Schau in dein Postfach' })).toBeVisible()
  await expect(page.getByText(email, { exact: false }).first()).toBeVisible()
  await page.getByTestId('open-mailbox').click()

  await expect(page.getByRole('heading', { name: 'Lokales Postfach' })).toBeVisible()
  const mail = page.getByTestId('mail-ConfirmEmail')
  await expect(mail).toContainText('Bestätige deine E-Mail-Adresse für WeeOo')
  await expect(mail).toContainText(`An: ${email}`)
  await mail.getByTestId('mail-link').click()

  await expect(page.getByRole('heading', { name: 'Adresse bestätigt' })).toBeVisible()
  await page.getByTestId('to-login').click()
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByRole('heading', { name: 'Was begeistert dich?' })).toBeVisible()
})

test('Konto: Wer sich vor der Bestätigung anmeldet, bekommt einen Hinweis und kann die Mail erneut anfordern', async ({
  page,
  request,
}) => {
  const email = uniqueEmail('unbestaetigt')
  await pending(request, email)

  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()

  await expect(page.getByText('Bitte bestätige zuerst deine E-Mail-Adresse.')).toBeVisible()
  await page.getByTestId('resend-confirmation').click()
  await expect(page.getByText('Die Mail ist unterwegs.')).toBeVisible()
  const mails = (await (
    await request.get('/api/dev/mailbox', { params: { to: email } })
  ).json()) as unknown[]
  expect(mails).toHaveLength(2)

  await confirmByMail(request, email)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByRole('heading', { name: 'Was begeistert dich?' })).toBeVisible()
})

test('Konto: Ein benutzter Bestätigungslink gilt nicht mehr, ein neuer lässt sich anfordern', async ({
  page,
  request,
}) => {
  const email = uniqueEmail('link')
  await pending(request, email)
  const link = await mailLink(request, email)
  await confirmByMail(request, email)

  await page.goto(`/confirm-email?userId=${link.userId}&token=${link.token}`)

  await expect(page.getByRole('heading', { name: 'Der Link gilt nicht (mehr)' })).toBeVisible()
  await page.getByLabel('E-Mail').fill(email)
  await page.getByRole('button', { name: 'Neuen Link anfordern' }).click()
  // Das Konto ist schon bestätigt: Es kommt keine zweite Mail, die Antwort bleibt trotzdem gleich.
  await expect(page.getByText('Die Mail ist unterwegs.')).toBeVisible()
})

test('Konto: Passwort vergessen, Link aus dem lokalen Postfach, neues Passwort, alter Link ungültig', async ({
  page,
  request,
}) => {
  const email = uniqueEmail('vergessen')
  await registerViaApi(request, email, 'Vergessen')

  await page.goto('/login')
  await page.getByTestId('forgot-link').click()
  await expect(page.getByRole('heading', { name: 'Passwort vergessen' })).toBeVisible()
  await page.getByLabel('E-Mail').fill(email)
  await page.getByRole('button', { name: 'Link senden' }).click()
  // Dieselbe Antwort gibt es auch für unbekannte Adressen.
  await expect(page.getByTestId('forgot-done')).toContainText(
    'Wenn es ein Konto mit dieser Adresse gibt',
  )
  await page.getByTestId('open-mailbox').click()

  const mail = page.getByTestId('mail-ResetPassword')
  await expect(mail).toContainText('Setze dein WeeOo-Passwort zurück')
  const href = await mail.getByTestId('mail-link').getAttribute('href')
  await mail.getByTestId('mail-link').click()

  await expect(page.getByRole('heading', { name: 'Neues Passwort wählen' })).toBeVisible()
  await page.getByLabel('Neues Passwort').fill('kurz')
  await page.getByRole('button', { name: 'Passwort speichern' }).click()
  await expect(page.getByText('mindestens 10 Zeichen')).toBeVisible()
  await page.getByLabel('Neues Passwort').fill(NEW_PASSWORD)
  await page.getByRole('button', { name: 'Passwort speichern' }).click()
  await expect(page.getByRole('heading', { name: 'Passwort geändert' })).toBeVisible()

  // Mit dem neuen Passwort geht es, mit dem alten nicht mehr.
  await page.getByTestId('to-login').click()
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByText('E-Mail oder Passwort ist falsch.')).toBeVisible()
  await page.getByLabel('Passwort').fill(NEW_PASSWORD)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByRole('heading', { name: 'Was begeistert dich?' })).toBeVisible()

  // Der Link gilt nur einmal.
  await page.goto(href!)
  await page.getByLabel('Neues Passwort').fill('Noch-ein-Passwort-77')
  await page.getByRole('button', { name: 'Passwort speichern' }).click()
  await expect(page.getByRole('heading', { name: 'Der Link gilt nicht (mehr)' })).toBeVisible()
  await expect(page.getByTestId('new-link')).toBeVisible()
})

test('App-Moderation: Das Team entscheidet eine Meldung gegen einen Gruppen-Admin', async ({
  browser,
  request,
}) => {
  test.setTimeout(150_000)
  const accounts = [
    await createWaitingAccount(request, 'anna', INTEREST_IDS),
    await createWaitingAccount(request, 'bea', INTEREST_IDS),
    await createWaitingAccount(request, 'carl', INTEREST_IDS),
    await createWaitingAccount(request, 'dora', INTEREST_IDS),
  ]
  await registerViaApi(request, TEAM_EMAIL, 'Team Test')
  const baseURL = `http://localhost:${process.env.E2E_WEB_PORT ?? '5173'}`
  const context = await browser.newContext({ baseURL, locale: 'de-DE' })
  const page = await context.newPage()
  try {
    // Eine Gruppe bildet sich, ein Mitglied meldet den Admin.
    let groupId = ''
    await expect
      .poll(
        async () => {
          const groups = (await (
            await request.get('/api/groups/mine', { headers: accounts[0]!.headers })
          ).json()) as { id: string }[]
          groupId = groups[0]?.id ?? ''
          return groupId
        },
        { timeout: 40_000 },
      )
      .not.toBe('')
    const detail = (await (
      await request.get(`/api/groups/${groupId}`, { headers: accounts[0]!.headers })
    ).json()) as {
      members: { userId: string; role: string; displayName: string }[]
    }
    const admin = detail.members.find((m) => m.role === 'Admin')!
    const adminAccount = accounts[['anna', 'bea', 'carl', 'dora'].indexOf(admin.displayName)]!
    const reporter = accounts.find((a) => a !== adminAccount)!
    const report = await request.post(`/api/groups/${groupId}/members/${admin.userId}/report`, {
      headers: reporter.headers,
      data: { reason: 'Harassment', details: 'Beleidigt andere im Chat' },
    })
    expect(report.status()).toBe(204)

    // Das Team meldet sich an und landet ohne Onboarding auf seiner Seite.
    await page.goto('/login')
    await page.getByLabel('E-Mail').fill(TEAM_EMAIL)
    await page.getByLabel('Passwort').fill(password)
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await expect(page.getByRole('heading', { name: 'App-Moderation' })).toBeVisible()
    await expect(page.getByTestId('nav-moderation')).toBeVisible()

    const card = page.getByTestId('open-reports').locator('li').first()
    await expect(card).toContainText(admin.displayName)
    await expect(card).toContainText('Beleidigt andere im Chat')
    await expect(card).toContainText('Gruppe:')
    await card.getByTestId('warn').click()
    await page.getByTestId('confirm').click()

    await expect(page.getByText(`${admin.displayName} wurde verwarnt.`)).toBeVisible()
    await expect(page.getByTestId('decided-reports')).toContainText(admin.displayName)
    // Die betroffene Person bekommt den Hinweis, ohne Melder und Text.
    const notices = (await (
      await request.get('/api/notices', { headers: adminAccount.headers })
    ).json()) as { type: string }[]
    expect(notices.map((n) => n.type)).toEqual(['Warning'])

    // Wer nicht zum Team gehört, kommt nicht auf die Seite.
    const other = await browser.newContext({ baseURL, locale: 'de-DE' })
    const otherPage = await other.newPage()
    await otherPage.goto('/login')
    await otherPage.getByLabel('E-Mail').fill(adminAccount.email)
    await otherPage.getByLabel('Passwort').fill(password)
    await otherPage.getByRole('button', { name: 'Anmelden' }).click()
    await expect(otherPage.getByRole('heading', { name: /Hallo /, level: 1 })).toBeVisible()
    await otherPage.goto('/moderation')
    await expect(otherPage).not.toHaveURL(/\/moderation/)
    await expect(otherPage.getByTestId('nav-moderation')).toHaveCount(0)
    await other.close()
  } finally {
    await context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})

test('Konto: Die neuen Seiten haben keine Barrierefreiheitsfehler (axe, WCAG 2.1 A/AA)', async ({
  page,
  request,
}) => {
  const email = uniqueEmail('axe')
  await pending(request, email)
  const link = await mailLink(request, email)
  const paths = [
    `/check-mail?email=${encodeURIComponent(email)}`,
    '/forgot-password',
    `/reset-password?userId=${link.userId}&token=${link.token}`,
    '/reset-password',
    `/confirm-email?userId=${link.userId}&token=ungueltig`,
    `/dev/mailbox?to=${encodeURIComponent(email)}`,
  ]
  for (const lang of ['de', 'en'] as const) {
    await page.goto('/login')
    await page.getByTestId('language-switch').selectOption(lang)
    for (const path of paths) {
      await page.goto(path)
      await expect(page.locator('h1').first()).toBeVisible()
      const result = await new AxeBuilder({ page })
        .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
        .analyze()
      expect(result.violations.map((v) => `${lang} ${path}: ${v.id}`)).toEqual([])
    }
  }
})
