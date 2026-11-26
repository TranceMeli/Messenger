import { expect, type Page } from '@playwright/test'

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
