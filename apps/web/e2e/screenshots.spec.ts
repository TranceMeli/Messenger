import { join } from 'node:path'
import { test } from '@playwright/test'
import { createWaitingAccount, password, retireUser } from './helpers'

/**
 * Erzeugt die Screenshots der Seite „Matching“ für docs/screenshots. Läuft nur auf Wunsch, damit die normale
 * Testsuite keine Bilder schreibt:
 *   SCREENSHOTS=1 npx playwright test screenshots
 */
test.skip(!process.env.SCREENSHOTS, 'Nur mit SCREENSHOTS=1')

const outDir = join(process.cwd(), '..', '..', 'docs', 'screenshots')

const variants = [
  { name: 'desktop-hell', width: 1000, height: 900, colorScheme: 'light' },
  { name: 'desktop-dunkel', width: 1000, height: 900, colorScheme: 'dark' },
  { name: 'mobil-hell', width: 375, height: 812, colorScheme: 'light' },
  { name: 'mobil-dunkel', width: 375, height: 812, colorScheme: 'dark' },
] as const

test('Screenshots der Seite „Matching“', async ({ browser, request }) => {
  const account = await createWaitingAccount(request, 'screenshot', [1, 4, 6, 10])
  // Pausiert, damit der Nutzer den Pool nicht beeinflusst. Der Schalter steht im Bild deshalb auf „aus“.
  await retireUser(request, account.headers)
  // Ein ausstehender Vorschlag, damit „Deine Vorschläge“ sichtbar ist.
  await request.post('/api/catalog/interests/suggestions', {
    headers: account.headers,
    data: { categoryId: 3, name: 'Brettspiele' },
  })

  const baseURL = `http://localhost:${process.env.E2E_WEB_PORT ?? '5173'}`
  for (const v of variants) {
    const context = await browser.newContext({
      baseURL,
      locale: 'de-DE',
      viewport: { width: v.width, height: v.height },
      colorScheme: v.colorScheme,
    })
    const page = await context.newPage()
    await page.goto('/login')
    await page.getByLabel('E-Mail').fill(account.email)
    await page.getByLabel('Passwort').fill(password)
    await page.getByRole('button', { name: 'Anmelden' }).click()
    await page.waitForURL((url) => !url.pathname.startsWith('/login'))

    await page.goto('/matching')
    await page.getByRole('heading', { name: 'Vorlieben' }).waitFor()

    await page.screenshot({ path: join(outDir, `matching-${v.name}.png`), fullPage: true })

    await page.getByRole('button', { name: /Interesse vorschlagen/ }).click()
    await page.getByLabel('Name des Interesses').waitFor()
    await page.screenshot({
      path: join(outDir, `matching-vorschlag-${v.name}.png`),
      fullPage: false,
    })
    await context.close()
  }
})
