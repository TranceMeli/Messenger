import { expect, test } from '@playwright/test'
import { createWaitingAccount, password, retireUser, uniqueEmail } from './helpers'

// Eigene Interessen, damit der Matching-Pool dieses Tests unter sich bleibt.
const INTEREST_IDS = [2, 4, 5]

test('Admin sieht Mitglieder, ändert die Gruppeninfo und ernennt einen Moderator', async ({
  page,
  request,
}) => {
  // Wer zuerst wartet, wird Admin. Deshalb entsteht die getestete Person zuerst, meldet sich aber über die Oberfläche an.
  const verwalten = await createWaitingAccount(request, 'Verwalten-Test', INTEREST_IDS)
  const helpers = []
  for (const number of [1, 2, 3]) helpers.push(await createWaitingAccount(request, `team${number}`, INTEREST_IDS))
  await page.goto('/login')
  await page.getByLabel('E-Mail').fill(verwalten.email)
  await page.getByLabel('Passwort').fill(password)
  await page.getByRole('button', { name: 'Anmelden' }).click()
  await expect(page.getByTestId('group-summary')).toBeVisible({ timeout: 20_000 })

  await page.getByRole('link', { name: 'Gruppen', exact: true }).click()
  await page.getByTestId('details-link').click()
  await expect(page).toHaveURL(/\/groups\/[0-9a-f-]+$/)
  await expect(page.getByTestId('members').getByRole('listitem')).toHaveCount(4)
  await expect(page.getByText('Verwalten-Test (Du)')).toBeVisible()
  await expect(page.getByTestId('members')).toContainText('Admin')

  // Name und Beschreibung ändern.
  await page.getByTestId('edit-info').click()
  await page.getByLabel('Name der Gruppe').fill('Foto-Freunde')
  await page.getByLabel('Beschreibung').fill('Wir tauschen Bilder und Ideen.')
  await page.getByRole('button', { name: 'Speichern' }).click()
  await expect(page.getByRole('heading', { name: 'Foto-Freunde' })).toBeVisible()
  await expect(page.getByText('Wir tauschen Bilder und Ideen.')).toBeVisible()
  await expect(page.getByText('Gruppeninfo gespeichert.')).toBeVisible()

  // Ein leerer Name wird abgelehnt, die Gruppe behält den alten Namen.
  await page.getByTestId('edit-info').click()
  await page.getByLabel('Name der Gruppe').fill('')
  await page.getByRole('button', { name: 'Speichern' }).click()
  await expect(page.getByRole('button', { name: 'Speichern' })).toBeVisible()
  await page.getByRole('button', { name: 'Abbrechen' }).click()
  await expect(page.getByRole('heading', { name: 'Foto-Freunde' })).toBeVisible()

  // Moderator ernennen und wieder entziehen.
  await page.getByTestId('promote').first().click()
  await expect(page.getByText(/ist jetzt Moderator\./)).toBeVisible()
  await expect(page.getByTestId('demote')).toHaveCount(1)
  await page.getByTestId('demote').click()
  await expect(page.getByText(/ist wieder Mitglied\./)).toBeVisible()
  await expect(page.getByTestId('demote')).toHaveCount(0)

  // Ein normales Mitglied darf das serverseitig nicht, auch wenn es die Anfrage selbst stellt.
  const mine = await request.get('/api/groups/mine', { headers: helpers[0]!.headers })
  const [group] = (await mine.json()) as { id: string }[]
  const forbidden = await request.put(`/api/groups/${group!.id}`, {
    headers: helpers[0]!.headers,
    data: { name: 'Gekapert', description: null },
  })
  expect(forbidden.status()).toBe(403)
  await page.reload()
  await expect(page.getByRole('heading', { name: 'Foto-Freunde' })).toBeVisible()

  // Wer die Gruppe nicht kennt, sieht keinen Hinweis auf ihre Existenz.
  // Die Person schließt das Onboarding nicht ab, damit sie in keinem Matching-Pool landet und andere Tests nicht stört.
  const email = uniqueEmail('fremd')
  const registered = await request.post('/api/auth/register', {
    data: { email, password, displayName: 'Fremd', platform: 'Web', deviceIdentifier: `e2e-${email}`, deviceName: 'E2E' },
  })
  const { accessToken } = (await registered.json()) as { accessToken: string }
  const stranger = { Authorization: `Bearer ${accessToken}` }
  expect((await request.get(`/api/groups/${group!.id}`, { headers: stranger })).status()).toBe(404)

  // Aufräumen: Alle schalten Zuordnungen ab und verlassen die Gruppe, damit sie niemanden aus anderen Tests aufnimmt.
  for (const account of [verwalten, ...helpers]) await retireUser(request, account.headers)
})
