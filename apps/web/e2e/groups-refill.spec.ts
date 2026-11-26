import { expect, test } from '@playwright/test'
import { chooseInterests, createWaitingUser, register, uniqueEmail } from './helpers'

// Eigene Interessen, damit der Matching-Pool dieses Tests unter sich bleibt.
const INTERESTS = ['Technologie', 'Gesellschaft', 'Musikproduktion']
const INTEREST_IDS = [7, 9, 3]

test('Eine Gruppe, die durch Austritte klein wird, sucht Mitglieder und wird zuerst aufgefüllt', async ({
  page,
  request,
}) => {
  const helpers = []
  for (const number of [1, 2, 3]) helpers.push(await createWaitingUser(request, `rest${number}`, INTEREST_IDS))

  await register(page, uniqueEmail('auffuellen'), 'Auffüllen-Test')
  await chooseInterests(page, INTERESTS)
  await page.getByRole('button', { name: 'Weiter' }).click()
  await page.getByRole('button', { name: 'Überspringen' }).click()
  await page.getByRole('button', { name: /Mit Standardwerten/ }).click()
  await expect(page.getByTestId('group-summary')).toBeVisible({ timeout: 20_000 })
  await page.getByRole('link', { name: 'Gruppen', exact: true }).click()
  await expect(page.getByText('4 Mitglieder')).toBeVisible()
  await expect(page.getByTestId('seeks-members')).toHaveCount(0)

  // Zwei Mitglieder gehen. Die Gruppe hat danach nur noch zwei Mitglieder.
  for (const headers of helpers.slice(0, 2)) {
    const mine = await request.get('/api/groups/mine', { headers })
    const [group] = (await mine.json()) as { id: string }[]
    expect((await request.post(`/api/groups/${group!.id}/leave`, { headers })).status()).toBe(204)
  }
  await page.reload()
  await expect(page.getByText('2 Mitglieder')).toBeVisible()
  await expect(page.getByTestId('seeks-members')).toContainText('Sucht Mitglieder')

  // Ein neuer passender Mensch landet beim nächsten Lauf in dieser Gruppe, nicht in einer neuen.
  await createWaitingUser(request, 'neu', INTEREST_IDS)
  await expect(async () => {
    await page.reload()
    await expect(page.getByText('3 Mitglieder')).toBeVisible({ timeout: 1_500 })
  }).toPass({ timeout: 20_000 })
  await expect(page.getByTestId('seeks-members')).toHaveCount(0)
})
