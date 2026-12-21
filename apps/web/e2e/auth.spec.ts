import { expect, test, type Page } from '@playwright/test'
import { confirmByMail, finishOnboarding } from './helpers'

const password = 'Sup3rGeheim-Passwort'
const email = `e2e-${Date.now()}@example.test`

test.describe.configure({ mode: 'serial' })

/** Jeder Test bekommt einen frischen Browser-Kontext, daher melden wir uns pro Test an. */
async function signIn(page: Page, heading: RegExp = /Hallo /) {
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByRole('heading', { name: heading })).toBeVisible()
}

test('Registrierung führt durch das Onboarding zur Startseite', async ({ page }) => {
  await page.goto('/')
  await expect(page).toHaveURL(/\/login/)

  await page.getByRole('link', { name: 'Jetzt registrieren' }).click()
  await page.getByLabel('Anzeigename').fill('Testperson')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Konto erstellen' }).click()

  // Ohne Mailserver liegt die Bestätigungsmail im lokalen Postfach (ADR-010). Erst danach ist die Anmeldung möglich.
  await expect(page.getByRole('heading', { name: 'Schau in dein Postfach' })).toBeVisible()
  await confirmByMail(page.request, email)
  await signIn(page, /Was begeistert dich/)

  await finishOnboarding(page)
  await expect(page.getByRole('heading', { name: /Hallo Testperson/ })).toBeVisible()
})

test('Sitzung übersteht einen Reload, ohne dass JavaScript an Tokens kommt', async ({ page }) => {
  await signIn(page)

  await page.reload()
  await expect(page.getByRole('heading', { name: /Hallo Testperson/ })).toBeVisible()

  // Der Refresh Token ist ein HttpOnly-Cookie und für Skripte unsichtbar. Im Web-Storage liegt kein Token.
  const visibleToScripts = await page.evaluate(() => ({
    cookie: document.cookie,
    storage: JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }),
  }))
  expect(visibleToScripts.cookie).not.toContain('weeoo_rt')
  expect(visibleToScripts.storage).not.toMatch(/eyJ/)

  const cookies = await page.context().cookies()
  const refresh = cookies.find((c) => c.name === 'weeoo_rt')
  expect(refresh?.httpOnly).toBe(true)
  expect(refresh?.sameSite).toBe('Strict')
  expect(refresh?.path).toBe('/api/auth')
})

test('Profil bearbeiten und speichern', async ({ page }) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Profil', exact: true }).click()
  await expect(page.getByLabel('Anzeigename')).toHaveValue('Testperson')

  await page.getByLabel('Anzeigename').fill('Melanie')
  await page.getByLabel('Kurzbeschreibung').fill('Zeichne gern.')
  await page.getByRole('switch', { name: 'Zuletzt online' }).click()
  await page.getByRole('button', { name: 'Speichern' }).click()
  await expect(page.getByText('Dein Profil wurde gespeichert.')).toBeVisible()

  await page.reload()
  await expect(page.getByLabel('Anzeigename')).toHaveValue('Melanie')
  await expect(page.getByLabel('Kurzbeschreibung')).toHaveValue('Zeichne gern.')
  await expect(page.getByRole('switch', { name: 'Zuletzt online' })).toHaveAttribute(
    'aria-checked',
    'true',
  )
})

test('Ungültige Profileingaben werden angezeigt', async ({ page }) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Profil', exact: true }).click()
  await expect(page.getByLabel('Anzeigename')).toBeVisible()
  await page.getByLabel('Anzeigename').fill('')
  await page.getByRole('button', { name: 'Speichern' }).click()
  await expect(page.getByText('Bitte gib einen Anzeigenamen ein.')).toBeVisible()
})

test('Geräteübersicht zeigt das aktuelle Gerät', async ({ page }) => {
  await signIn(page)
  await page.getByRole('link', { name: 'Geräte', exact: true }).click()
  await expect(page.getByText('Dieses Gerät')).toBeVisible()
})

test('Abmelden beendet die Sitzung und schützt die Seiten', async ({ page }) => {
  await signIn(page)
  await page.getByRole('button', { name: 'Abmelden' }).click()
  await expect(page).toHaveURL(/\/login/)

  await page.goto('/profile')
  await expect(page).toHaveURL(/\/login\?redirect=(%2F|\/)profile/)

  await page.reload()
  await expect(page).toHaveURL(/\/login/)
})

test('Falsches Passwort zeigt eine verständliche Meldung', async ({ page }) => {
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill('Falsches-Passwort1')
  await page.getByRole('button', { name: 'Anmelden' }).click()

  await expect(page.getByRole('alert')).toContainText('E-Mail oder Passwort ist falsch.')
})

test('Dunkelmodus lässt sich umschalten', async ({ page }) => {
  await page.goto('/login')
  const html = page.locator('html')
  const before = await html.getAttribute('data-theme')

  await page.getByRole('button', { name: /Zum (dunklen|hellen) Modus wechseln/ }).click()

  await expect(html).not.toHaveAttribute('data-theme', before ?? '')
})
