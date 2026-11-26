import { expect, test } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

test.describe.configure({ mode: 'serial' })

// Eigene Namen je Lauf: Die Datenbank ist frisch, aber die Tests innerhalb eines Laufs teilen sie.
const letters =
  Math.random()
    .toString(36)
    .replace(/[^a-z]/g, '')
    .slice(0, 8) || 'abcdefgh'
const suggestedName = `Brettspiele ${letters}`

test('Matching-Einstellungen lassen sich nach dem Onboarding ändern und bleiben gespeichert', async ({
  browser,
  request,
}) => {
  const account = await createWaitingAccount(request, 'einstellungen', [1, 2, 3])
  // Pausiert, damit der Nutzer den Matching-Pool anderer Tests nicht beeinflusst.
  await retireUser(request, account.headers)
  const { context, page } = await signInAs(browser, account.email)

  await page
    .getByRole('navigation', { name: 'Hauptnavigation' })
    .getByRole('link', { name: 'Matching' })
    .click()
  await expect(page.getByRole('heading', { name: 'Matching', level: 1 })).toBeVisible()

  // Alles ist vorbelegt, auch der Schalter steht auf „aus“.
  await expect(page.getByRole('button', { name: 'Zeichnen', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  )
  await expect(page.getByRole('switch', { name: /Neue Zuordnungen erlauben/ })).toHaveAttribute(
    'aria-checked',
    'false',
  )

  await page.getByRole('radio', { name: /Klein/ }).click()
  await page.getByRole('radio', { name: 'Nur Interessen' }).click()
  await page.getByRole('switch', { name: /Neue Zuordnungen erlauben/ }).click()
  await page.getByRole('button', { name: 'Vorlieben speichern' }).click()
  await expect(page.getByText('Vorlieben gespeichert.')).toBeVisible()

  await page.reload()
  await expect(page.getByRole('radio', { name: /Klein/ })).toHaveAttribute('aria-checked', 'true')
  await expect(page.getByRole('radio', { name: 'Nur Interessen' })).toHaveAttribute(
    'aria-checked',
    'true',
  )
  await expect(page.getByRole('switch', { name: /Neue Zuordnungen erlauben/ })).toHaveAttribute(
    'aria-checked',
    'true',
  )

  // Weniger als drei Interessen lassen sich nicht speichern.
  await page.getByRole('button', { name: 'Zeichnen', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Interessen speichern' })).toBeDisabled()
  await expect(page.getByText('Noch 1 fehlen.')).toBeVisible()
  await page.getByRole('button', { name: 'Sport', exact: true }).click()
  await page.getByRole('button', { name: 'Interessen speichern' }).click()
  await expect(page.getByText('Interessen gespeichert.')).toBeVisible()

  await page.reload()
  await expect(page.getByRole('button', { name: 'Sport', exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  )
  await expect(page.getByRole('button', { name: 'Zeichnen', exact: true })).toHaveAttribute(
    'aria-pressed',
    'false',
  )

  // Pausieren wieder ausschalten, damit niemand im Pool zurückbleibt.
  await page.getByRole('switch', { name: /Neue Zuordnungen erlauben/ }).click()
  await page.getByRole('button', { name: 'Vorlieben speichern' }).click()
  await expect(page.getByText('Vorlieben gespeichert.')).toBeVisible()
  await context.close()
  await retireUser(request, account.headers)
})

test('Vorgeschlagene Interessen sind privat und erscheinen nach drei Vorschlägen für alle', async ({
  browser,
  request,
}) => {
  const author = await createWaitingAccount(request, 'vorschlag-a', [1, 2, 3])
  const second = await createWaitingAccount(request, 'vorschlag-b', [1, 2, 3])
  const third = await createWaitingAccount(request, 'vorschlag-c', [1, 2, 3])
  for (const account of [author, second, third]) await retireUser(request, account.headers)

  const { context, page } = await signInAs(browser, author.email)
  await page.goto('/matching')

  await page.getByRole('button', { name: /Interesse vorschlagen/ }).click()
  await expect(page.getByText('erst nur für dich sichtbar')).toBeVisible()
  await page.getByLabel('Name des Interesses').fill(suggestedName)
  await page.getByRole('button', { name: 'Vorschlagen', exact: true }).click()

  await expect(page.getByRole('status').filter({ hasText: 'wird geprüft' })).toBeVisible()
  await expect(page.getByTestId('my-suggestions')).toContainText(suggestedName)
  await expect(page.getByTestId('my-suggestions')).toContainText('Wird geprüft')
  // Noch nicht auswählbar: Es gibt keinen Chip dafür.
  await expect(page.getByRole('button', { name: suggestedName, exact: true })).toHaveCount(0)

  // Ein ungeeigneter Name wird am Feld erklärt.
  await page.getByLabel('Name des Interesses').fill('Nazi Treffen')
  await page.getByRole('button', { name: 'Vorschlagen', exact: true }).click()
  await expect(page.getByText('Dieser Name ist nicht möglich.')).toBeVisible()

  // Zwei weitere Mitglieder schlagen dasselbe vor. Der zweite Vorschlag genügt noch nicht, der dritte schon.
  const suggest = (headers: Record<string, string>) =>
    request.post('/api/catalog/interests/suggestions', {
      headers,
      data: { categoryId: 3, name: suggestedName.toUpperCase() },
    })
  const secondResult = (await (await suggest(second.headers)).json()) as { outcome: string }
  expect(secondResult.outcome).toBe('Supported')
  await page.reload()
  await expect(page.getByRole('button', { name: suggestedName, exact: true })).toHaveCount(0)

  const thirdResult = (await (await suggest(third.headers)).json()) as { outcome: string }
  expect(thirdResult.outcome).toBe('Approved')

  await page.reload()
  const chip = page.getByRole('button', { name: suggestedName, exact: true })
  await expect(chip).toBeVisible()
  await expect(page.getByTestId('my-suggestions')).toHaveCount(0)

  // Jetzt lässt es sich auswählen und speichern wie jedes andere Interesse.
  await chip.click()
  await page.getByRole('button', { name: 'Interessen speichern' }).click()
  await expect(page.getByText('Interessen gespeichert.')).toBeVisible()
  await page.reload()
  await expect(page.getByRole('button', { name: suggestedName, exact: true })).toHaveAttribute(
    'aria-pressed',
    'true',
  )

  await context.close()
})

test('Die Matching-Seite ist per Tastatur bedienbar', async ({ browser, request }) => {
  const account = await createWaitingAccount(request, 'tastatur', [1, 2, 3])
  await retireUser(request, account.headers)
  const { context, page } = await signInAs(browser, account.email)
  await page.goto('/matching')

  const toggle = page.getByRole('button', { name: /Interesse vorschlagen/ })
  await toggle.focus()
  await page.keyboard.press('Enter')
  await expect(toggle).toHaveAttribute('aria-expanded', 'true')
  await expect(page.getByLabel('Name des Interesses')).toBeVisible()

  await context.close()
})
