import { expect, test } from '@playwright/test'
import { chooseInterests, password, register, uniqueEmail } from './helpers'

const email = uniqueEmail('onboarding')

test.describe.configure({ mode: 'serial' })

test('Neue Nutzer werden ins Onboarding geführt und kommen ohne Abschluss nicht weiter', async ({
  page,
}) => {
  await register(page, email, 'Onboarding-Test')

  await expect(page).toHaveURL(/\/onboarding\/interests/)
  await expect(page.getByRole('heading', { name: 'Was begeistert dich?' })).toBeVisible()

  // Geschützte Seiten leiten zurück ins Onboarding.
  await page.goto('/profile')
  await expect(page).toHaveURL(/\/onboarding\/interests/)

  // Das Onboarding zeigt keine Hauptnavigation.
  await expect(page.getByRole('navigation', { name: 'Hauptnavigation' })).toHaveCount(0)
})

test('Weiter ist erst ab drei Interessen möglich und erklärt, was fehlt', async ({ page }) => {
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page).toHaveURL(/\/onboarding\/interests/)

  const next = page.getByRole('button', { name: 'Weiter' })
  await expect(next).toBeDisabled()
  await expect(page.getByRole('status').filter({ hasText: 'Noch 3 fehlen' })).toBeVisible()

  await chooseInterests(page, ['Zeichnen', 'Musik'])
  await expect(page.getByRole('status').filter({ hasText: 'Noch 1 fehlen' })).toBeVisible()
  await expect(next).toBeDisabled()

  await chooseInterests(page, ['Gaming'])
  await expect(next).toBeEnabled()
  await expect(page.getByRole('button', { name: 'Gaming', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  )
})

test('Das gesamte Onboarding führt zum Wartezustand und bleibt gespeichert', async ({ page }) => {
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()

  // Schritt 1: Interessen
  await chooseInterests(page, ['Zeichnen', 'Programmierung', 'Gaming'])
  await page.getByRole('button', { name: 'Weiter' }).click()

  // Schritt 2: Ziele (optional)
  await expect(page.getByRole('heading', { name: 'Was möchtest du hier tun?' })).toBeVisible()
  await page.getByRole('checkbox', { name: /Gemeinsame Projekte/ }).click()
  await expect(page.getByRole('checkbox', { name: /Gemeinsame Projekte/ })).toHaveAttribute(
    'aria-checked',
    'true',
  )
  await page.getByRole('button', { name: 'Weiter' }).click()

  // Schritt 3: Präferenzen (optional)
  await expect(page.getByRole('heading', { name: 'Wie magst du es?' })).toBeVisible()
  await page.getByRole('radio', { name: /Klein/ }).click()
  await page.getByRole('button', { name: 'Abends', exact: true }).click()
  await page.getByRole('button', { name: /Fertig/ }).click()

  // Wartezustand auf der Startseite
  await expect(page.getByTestId('matching-status')).toContainText('Wird gesucht')
  await expect(page.getByTestId('matching-status')).toContainText(
    'Passende Menschen werden gesucht',
  )

  // Nach einem Reload bleibt der Abschluss erhalten, es gibt kein erneutes Onboarding.
  await page.reload()
  await expect(page.getByTestId('matching-status')).toBeVisible()
  await expect(page).not.toHaveURL(/onboarding/)
})

test('Interessen lassen sich nach dem Onboarding anpassen, die Auswahl ist vorbelegt', async ({
  page,
}) => {
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByTestId('matching-status')).toBeVisible()

  await page.getByRole('link', { name: 'Interessen anpassen' }).click()

  await expect(page.getByRole('button', { name: 'Zeichnen', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  )
  await expect(page.getByRole('button', { name: 'Musik', exact: true })).toHaveAttribute(
    'aria-pressed',
    'false',
  )

  await chooseInterests(page, ['Musik'])
  await page.getByRole('button', { name: 'Weiter' }).click()
  await page.getByRole('button', { name: 'Überspringen' }).click()
  await page.getByRole('button', { name: /Mit Standardwerten/ }).click()

  // Die Änderung ist gespeichert: Beim erneuten Öffnen sind jetzt vier Interessen gewählt.
  await expect(page.getByTestId('matching-status')).toBeVisible()
  await page.getByRole('link', { name: 'Interessen anpassen' }).click()
  await expect(page.getByRole('button', { name: 'Musik', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  )
  await expect(page.getByRole('status').filter({ hasText: '4 gewählt' })).toBeVisible()
})

test('Der Wartezustand ist per Tastatur bedienbar', async ({ page }) => {
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByTestId('matching-status')).toBeVisible()

  await page.getByRole('link', { name: 'Interessen anpassen' }).focus()
  await page.keyboard.press('Enter')

  await expect(page).toHaveURL(/\/onboarding\/interests/)
})
