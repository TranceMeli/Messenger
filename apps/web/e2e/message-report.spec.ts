import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'

// Wie in den anderen Tests: eigene Interessen, und am Ende räumen alle auf, damit der Matching-Pool sauber bleibt.
const INTEREST_IDS = [2, 4, 5]

async function shot(page: Page, name: string) {
  if (process.env.CHAT_SHOTS) await page.screenshot({ path: `${process.env.CHAT_SHOTS}/${name}.png` })
}

async function sendVia(request: APIRequestContext, headers: Record<string, string>, conversationId: string, body: string) {
  const sent = await request.post(`/api/conversations/${conversationId}/messages`, {
    headers,
    data: { clientMessageId: crypto.randomUUID(), body },
  })
  expect(sent.status()).toBe(201)
}

test('Nachrichten melden: Menü, Auszug, Doppelmeldung, private Nachricht, Moderation sieht den Text', async ({
  browser,
  request,
}) => {
  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]

  const c = await signInAs(browser, carl.email)
  const a = await signInAs(browser, anna.email)
  const b = await signInAs(browser, bea.email)

  try {
    // Die Gruppe entsteht automatisch. Anna wartete zuerst und ist Admin.
    let groupId = ''
    await expect
      .poll(async () => {
        const mine = (await (await request.get('/api/groups/mine', { headers: anna.headers })).json()) as { id: string }[]
        groupId = mine[0]?.id ?? ''
        return groupId
      }, { timeout: 25_000 })
      .not.toBe('')
    const chatId = ((await (await request.get(`/api/groups/${groupId}/conversation`, { headers: bea.headers })).json()) as { conversationId: string }).conversationId

    // 1. Bea schreibt etwas, das Carl melden will.
    await sendVia(request, bea.headers, chatId, 'Das ist eine unfreundliche Nachricht')

    // 2. Carl öffnet das Menü der Nachricht, meldet sie und sieht Bestätigung. Eigene Nachrichten haben kein Melden.
    await c.page.goto(`/chat/${chatId}`)
    const message = c.page.getByTestId('message-list').getByText('Das ist eine unfreundliche Nachricht')
    await expect(message).toBeVisible()
    await message.hover()
    await c.page.getByTestId('message-menu').click()
    await shot(c.page, 'melden-01-menue')
    // Antworten, Kopieren und Melden. Die Reaktionsleiste sind „menuitemcheckbox“, keine einfachen Einträge.
    await expect(c.page.getByRole('menuitem')).toHaveText([/Antworten/, /Kopieren/, /Nachricht melden/])
    await c.page.getByTestId('menu-report').click()
    const dialog = c.page.getByRole('dialog')
    await expect(dialog).toContainText('Nachricht von bea melden')
    await expect(dialog.getByTestId('report-quote')).toContainText('Das ist eine unfreundliche Nachricht')
    await dialog.getByTestId('report-send').click()
    await expect(dialog).toContainText('Bitte wähle einen Grund aus.')
    await dialog.getByLabel('Belästigung oder Beleidigung').check()
    await dialog.getByRole('textbox').fill('Wiederholt unfreundlich')
    await shot(c.page, 'melden-02-dialog')
    await dialog.getByTestId('report-send').click()
    await expect(c.page.getByTestId('report-notice')).toContainText('bei den Moderatoren angekommen')
    await expect(dialog).toHaveCount(0)

    // 3. Eine zweite Meldung gegen dieselbe Person wird erklärt abgelehnt.
    await message.hover()
    await c.page.getByTestId('message-menu').click()
    await c.page.getByTestId('menu-report').click()
    await c.page.getByRole('dialog').getByLabel('Spam oder Werbung').check()
    await c.page.getByRole('dialog').getByTestId('report-send').click()
    await expect(c.page.getByRole('dialog')).toContainText('bereits gemeldet')
    await c.page.getByTestId('report-cancel').click()

    // 4. Bea kann ihre eigene Nachricht nicht melden (das Menü bietet nur Bearbeiten und Löschen) und sieht nichts von der Meldung.
    await b.page.goto(`/chat/${chatId}`)
    await expect(b.page.getByTestId('message-list').getByText('unfreundliche')).toBeVisible()
    await b.page.getByTestId('message-menu').click()
    await expect(b.page.getByTestId('menu-delete')).toBeVisible()
    await expect(b.page.getByTestId('menu-report')).toHaveCount(0)
    await b.page.keyboard.press('Escape')
    await expect(b.page.locator('body')).not.toContainText('gemeldet')

    // 5. Anna als Admin sieht die Meldung samt kopiertem Text und Quelle.
    await a.page.goto(`/groups/${groupId}/reports`)
    const report = a.page.getByTestId('open-reports').getByRole('listitem').filter({ hasText: 'bea' })
    await expect(report).toContainText('Gemeldet von carl')
    await expect(report).toContainText('Wiederholt unfreundlich')
    await expect(report.getByTestId('reported-message')).toContainText('Das ist eine unfreundliche Nachricht')
    await expect(report.getByTestId('message-source')).toContainText('Aus dem Gruppenchat')
    await shot(a.page, 'melden-03-moderation')

    // 6. Private Nachricht: Carl und Dora schreiben privat, Carl meldet. Der Dialog nennt die zuständige Gruppe.
    const direct = await request.post('/api/conversations/direct', { headers: carl.headers, data: { userId: await userId(request, dora.headers) } })
    const directId = ((await direct.json()) as { conversationId: string }).conversationId
    await sendVia(request, dora.headers, directId, 'Eine private Beleidigung')
    await c.page.goto(`/chat/${directId}`)
    await c.page.getByTestId('message-list').getByText('Eine private Beleidigung').hover()
    await c.page.getByTestId('message-menu').click()
    await c.page.getByTestId('menu-report').click()
    await expect(c.page.getByTestId('report-private-note')).toContainText('nicht euren ganzen Chat')
    await shot(c.page, 'melden-04-privat')
    await c.page.getByRole('dialog').getByLabel('Hassrede oder Diskriminierung').check()
    await c.page.getByRole('dialog').getByTestId('report-send').click()
    await expect(c.page.getByTestId('report-notice')).toBeVisible()

    await a.page.reload()
    const privateReport = a.page.getByTestId('open-reports').getByRole('listitem').filter({ hasText: 'dora' })
    await expect(privateReport.getByTestId('reported-message')).toContainText('Eine private Beleidigung')
    await expect(privateReport.getByTestId('message-source')).toContainText('privaten Unterhaltung')
  } finally {
    for (const session of [a, b, c]) await session.context.close()
    for (const account of accounts) await retireUser(request, account.headers)
  }
})

async function userId(request: APIRequestContext, headers: Record<string, string>) {
  return ((await (await request.get('/api/profile/me', { headers })).json()) as { userId: string }).userId
}
