import { mkdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import AxeBuilder from '@axe-core/playwright'
import { expect, test, type Page } from '@playwright/test'
import { createWaitingAccount, retireUser, signInAs } from './helpers'
import { makePng } from './png'

/**
 * Abnahme-Durchgang für Phase 6: bedient die Oberfläche mit mehreren Konten, macht Bilder in Hell, Dunkel und Handybreite
 * und prüft die Barrierefreiheit mit axe. Ergebnisse und Bilder landen in docs/abnahme/phase-6/. Läuft nur auf Wunsch,
 * damit die normale Suite keine Dateien schreibt:
 *   ABNAHME=1 npx playwright test abnahme-phase-6
 * Ein Schritt, der scheitert, bricht den Durchgang nicht ab, er steht als Befund im Ergebnis. Am Ende schlägt der Test fehl,
 * wenn es Befunde gab.
 */
test.skip(!process.env.ABNAHME, 'Nur mit ABNAHME=1')
// Eine Aktion auf ein fehlendes Element soll als Befund enden und nicht bis zum Ende des Tests warten.
test.use({ actionTimeout: 8_000 })

const OUT = join(process.cwd(), '..', '..', 'docs', 'abnahme', 'phase-6')
const INTEREST_IDS = [2, 4, 5]
const DESKTOP = { width: 1280, height: 800 }
const MOBILE = { width: 375, height: 812 }

interface Check {
  id: string
  titel: string
  ok: boolean
  detail?: string
}
interface AxeFinding {
  seite: string
  schema: string
  regel: string
  schwere: string
  hinweis: string
  elemente: number
  beispiel: string
  /** Was axe am ersten betroffenen Element konkret bemängelt. */
  detail: string
}

const checks: Check[] = []
const axeFindings: AxeFinding[] = []
const bilder: string[] = []

/** Führt einen Schritt aus. Scheitert er, wird das festgehalten und der Durchgang geht weiter. */
async function check(id: string, titel: string, run: () => Promise<void>) {
  try {
    await run()
    checks.push({ id, titel, ok: true })
  } catch (e) {
    checks.push({ id, titel, ok: false, detail: String(e).split('\n').slice(0, 4).join(' ') })
  }
}

async function shoot(page: Page, name: string, fullPage = false) {
  const file = `${name}.png`
  await page.screenshot({ path: join(OUT, file), fullPage })
  bilder.push(file)
}

/** Prüft die Seite mit axe auf Verstöße gegen WCAG 2.1 A und AA und hält sie fest. */
async function a11y(page: Page, seite: string, schema: 'hell' | 'dunkel') {
  const result = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'])
    .analyze()
  for (const v of result.violations)
    axeFindings.push({
      seite,
      schema,
      regel: v.id,
      schwere: v.impact ?? 'unbekannt',
      hinweis: v.help,
      elemente: v.nodes.length,
      beispiel: v.nodes[0]?.target.join(' ') ?? '',
      detail:
        (v.nodes[0]?.html ?? '').slice(0, 300) +
        ' | ' +
        (v.nodes[0]?.failureSummary ?? '').replace(/\s+/g, ' ').slice(0, 400),
    })
}

const composer = (page: Page) => page.getByTestId('composer')
/** Die Nachricht mit diesem Text. Der Verlauf trägt selbst eine Kennung mit „message-“, deshalb innerhalb davon suchen. */
const message = (page: Page, text: string) =>
  page
    .getByTestId('message-list')
    .locator('[data-testid^="message-"]')
    .filter({ hasText: text })
    .first()

test('Abnahme Phase 6: Durchgang, Bilder, Barrierefreiheit', async ({ browser, request }) => {
  test.setTimeout(300_000)
  mkdirSync(OUT, { recursive: true })

  const anna = await createWaitingAccount(request, 'anna', INTEREST_IDS)
  const bea = await createWaitingAccount(request, 'bea', INTEREST_IDS)
  const carl = await createWaitingAccount(request, 'carl', INTEREST_IDS)
  const dora = await createWaitingAccount(request, 'dora', INTEREST_IDS)
  const accounts = [anna, bea, carl, dora]
  const a = await signInAs(browser, anna.email)
  const b = await signInAs(browser, bea.email)

  try {
    for (const s of [a, b]) await s.page.setViewportSize(DESKTOP)

    // Bea gibt „Zuletzt online“ frei, damit es in der Mitgliederliste erscheint.
    const profile = (await (
      await request.get('/api/profile/me', { headers: bea.headers })
    ).json()) as Record<string, unknown>
    await request.put('/api/profile/me', {
      headers: bea.headers,
      data: { ...profile, showLastSeen: true },
    })

    // --- 1. Chat öffnen und Inhalte anlegen -----------------------------------------------------------------------
    await a.page.goto('/chats')
    const row = a.page.getByTestId('chats-view').getByRole('link').first()
    await expect(row).toBeVisible({ timeout: 25_000 })
    await row.click()
    await expect(a.page).toHaveURL(/\/chat\/[0-9a-f-]+$/)
    const chatId = new URL(a.page.url()).pathname.split('/').pop()!

    type Sent = { id: string; seq: number }
    const send = async (
      who: { headers: Record<string, string> },
      body: string,
      replyTo?: string,
    ): Promise<Sent> => {
      const r = await request.post(`/api/conversations/${chatId}/messages`, {
        headers: who.headers,
        data: { clientMessageId: crypto.randomUUID(), body, replyToMessageId: replyTo },
      })
      expect(r.ok()).toBe(true)
      return (await r.json()) as Sent
    }

    const first = await send(bea, 'Hallo zusammen! Hat jemand Lust auf einen Ausflug am Samstag?')
    await send(carl, 'Ja, gern! Ich bringe Kaffee mit.')
    const wrong = await send(carl, 'Ups, falscher Chat')
    await request.delete(`/api/conversations/${chatId}/messages/${wrong.seq}`, {
      headers: carl.headers,
    })
    const upload = await request.post(`/api/conversations/${chatId}/attachments`, {
      headers: bea.headers,
      multipart: {
        clientMessageId: crypto.randomUUID(),
        caption: 'So sieht die Strecke aus',
        file: { name: 'Strecke.png', mimeType: 'image/png', buffer: makePng(640, 400) },
      },
    })
    expect(upload.ok()).toBe(true)
    await request.put(`/api/conversations/${chatId}/messages/${first.seq}/reaction`, {
      headers: carl.headers,
      data: { emoji: '👍', active: true },
    })
    await request.put(`/api/conversations/${chatId}/messages/${first.seq}/reaction`, {
      headers: anna.headers,
      data: { emoji: '👍', active: true },
    })

    await a.page.reload()
    // Anna antwortet über die Oberfläche auf Beas Frage.
    await check('chat-antwort', 'Antworten mit Zitat über die Oberfläche', async () => {
      const original = message(a.page, 'Ausflug am Samstag')
      await original.hover()
      await original.getByTestId('message-menu').click()
      await original.getByTestId('menu-reply').click()
      await composer(a.page).fill('Super, dann treffen wir uns um 10 Uhr am Bahnhof.')
      await composer(a.page).press('Enter')
      await expect(
        a.page.getByTestId('message-list').getByText('treffen wir uns um 10 Uhr am Bahnhof'),
      ).toBeVisible()
    })
    const annasText = message(a.page, 'treffen wir uns um 10 Uhr')
    await check(
      'chat-bearbeiten',
      'Eigene Nachricht bearbeiten (Vermerk „bearbeitet“)',
      async () => {
        await annasText.hover()
        await annasText.getByTestId('message-menu').click()
        await annasText.getByTestId('menu-edit').click()
        await composer(a.page).fill('Super, dann treffen wir uns um 10:30 Uhr am Bahnhof.')
        await composer(a.page).press('Enter')
        await expect(a.page.getByTestId('edited-mark')).toBeVisible()
      },
    )

    // --- 2. Desktop, hell ------------------------------------------------------------------------------------------
    await check(
      'chat-inhalt',
      'Chat zeigt Text, Zitat, Reaktionen, Gelöscht-Platzhalter und Bild',
      async () => {
        const list = a.page.getByTestId('message-list')
        await expect(list.getByText('Ich bringe Kaffee mit')).toBeVisible()
        await expect(list.getByTestId('deleted-message')).toBeVisible()
        await expect(list.getByRole('img', { name: 'Strecke.png' })).toBeVisible()
        await expect(list.getByText('Ausflug am Samstag').first()).toBeVisible()
      },
    )
    await shoot(a.page, '01-chat-hell')
    await a11y(a.page, 'Chat', 'hell')

    await check('chat-bildansicht', 'Bildansicht öffnet und schließt mit Escape', async () => {
      await a.page.getByTestId('message-list').getByRole('img', { name: 'Strecke.png' }).click()
      await expect(a.page.getByRole('dialog')).toBeVisible()
      await shoot(a.page, '02-bildansicht')
      await a.page.keyboard.press('Escape')
      await expect(a.page.getByRole('dialog')).toBeHidden()
    })

    // --- 3. Suche ---------------------------------------------------------------------------------------------------
    await a.page.goto('/chats')
    await expect(a.page.getByTestId('chats-view').getByRole('link').first()).toBeVisible()
    await check('suche', 'Suche mit Strg+K findet die Nachricht und springt zu ihr', async () => {
      await a.page.keyboard.press('Control+k')
      await expect(a.page.getByTestId('search-input')).toBeFocused()
      await a.page.getByTestId('search-input').fill('bahnhof')
      const hit = a.page.getByTestId('search-messages').getByRole('link').first()
      await expect(hit.locator('mark')).toBeVisible()
      await shoot(a.page, '03-suche-treffer')
      await a11y(a.page, 'Suche', 'hell')
      await hit.click()
      await expect(a.page).toHaveURL(/\?m=\d+$/)
      await expect(
        a.page.getByTestId('message-list').getByText('10:30 Uhr am Bahnhof'),
      ).toBeInViewport()
    })

    // --- 4. Liste mit Anheften und Archiv ----------------------------------------------------------------------------
    const beaId = (
      (await (await request.get('/api/profile/me', { headers: bea.headers })).json()) as {
        userId: string
      }
    ).userId
    const direct = await request.post('/api/conversations/direct', {
      headers: anna.headers,
      data: { userId: beaId },
    })
    expect(direct.ok()).toBe(true)
    const directId = ((await direct.json()) as { conversationId: string }).conversationId
    await request.put(`/api/conversations/${chatId}/pin`, {
      headers: anna.headers,
      data: { pinned: true },
    })
    await request.put(`/api/conversations/${directId}/archive`, {
      headers: anna.headers,
      data: { archived: true },
    })
    await a.page.goto('/chats')
    await check('liste', 'Liste zeigt „Angeheftet“ und den Eintrag „Archiviert“', async () => {
      await expect(a.page.getByTestId('pinned-section')).toBeVisible()
      await expect(a.page.getByTestId('open-archive')).toContainText('1')
    })
    await shoot(a.page, '04-liste-hell')
    await a11y(a.page, 'Chat-Liste', 'hell')

    // --- 5. Einstellungen --------------------------------------------------------------------------------------------
    await a.page.goto('/settings')
    await check(
      'einstellungen',
      'Einstellungsseite zeigt Datenschutz, Darstellung und Push-Zustand',
      async () => {
        await expect(a.page.getByTestId('setting-read-receipts')).toBeVisible()
        await expect(a.page.getByTestId('push-row')).toBeVisible()
      },
    )
    await shoot(a.page, '05-einstellungen-hell', true)
    await a11y(a.page, 'Einstellungen', 'hell')
    await check(
      'tastatur',
      'Schalter der Einstellungen sind per Tab erreichbar und mit der Leertaste bedienbar',
      async () => {
        const read = a.page.getByTestId('setting-typing').getByRole('switch')
        let reached = false
        for (let i = 0; i < 40 && !reached; i++) {
          await a.page.keyboard.press('Tab')
          reached = await read.evaluate((el) => el === document.activeElement)
        }
        expect(reached).toBe(true)
        const before = await read.getAttribute('aria-checked')
        await Promise.all([
          a.page.waitForResponse(
            (r) => r.url().includes('/api/settings') && r.request().method() === 'PUT',
          ),
          a.page.keyboard.press('Space'),
        ])
        expect(await read.getAttribute('aria-checked')).not.toBe(before)
        await Promise.all([
          a.page.waitForResponse(
            (r) => r.url().includes('/api/settings') && r.request().method() === 'PUT',
          ),
          a.page.keyboard.press('Space'),
        ])
      },
    )

    // --- 6. Mitglieder mit „Zuletzt online“ --------------------------------------------------------------------------
    const groups = (await (
      await request.get('/api/groups/mine', { headers: anna.headers })
    ).json()) as { id: string }[]
    await a.page.goto(`/groups/${groups[0]!.id}`)
    await check(
      'zuletzt-online',
      'Mitgliederliste zeigt „Zuletzt online“ nur für das freigebende Mitglied',
      async () => {
        await expect(a.page.getByTestId('last-seen')).toHaveCount(1)
        await expect(a.page.getByTestId('last-seen')).toContainText('heute online')
      },
    )
    await shoot(a.page, '06-gruppe-mitglieder-hell', true)
    await a11y(a.page, 'Gruppe', 'hell')

    // --- 7. Dunkel ---------------------------------------------------------------------------------------------------
    await a.page.emulateMedia({ colorScheme: 'dark' })
    for (const [pfad, name, seite] of [
      [`/chat/${chatId}`, '07-chat-dunkel', 'Chat'],
      ['/chats', '08-liste-dunkel', 'Chat-Liste'],
      ['/settings', '09-einstellungen-dunkel', 'Einstellungen'],
      [`/groups/${groups[0]!.id}`, '10-gruppe-dunkel', 'Gruppe'],
    ] as const) {
      await a.page.goto(pfad)
      await a.page.waitForTimeout(800)
      await expect(a.page.locator('html')).toHaveAttribute('data-theme', 'dark')
      await shoot(a.page, name, name.includes('einstellungen') || name.includes('gruppe'))
      await a11y(a.page, seite, 'dunkel')
    }
    await a.page.emulateMedia({ colorScheme: 'light' })

    // --- 8. Handybreite ----------------------------------------------------------------------------------------------
    await a.page.setViewportSize(MOBILE)
    for (const [pfad, name, seite] of [
      ['/chats', '11-liste-mobil', 'Chat-Liste (Handy)'],
      [`/chat/${chatId}`, '12-chat-mobil', 'Chat (Handy)'],
      ['/settings', '13-einstellungen-mobil', 'Einstellungen (Handy)'],
    ] as const) {
      await a.page.goto(pfad)
      await a.page.waitForTimeout(800)
      await check(`mobil-${name}`, `${seite}: kein waagerechtes Scrollen`, async () => {
        const overflow = await a.page.evaluate(
          () => document.documentElement.scrollWidth - window.innerWidth,
        )
        expect(overflow).toBeLessThanOrEqual(1)
      })
      await shoot(a.page, name, name.includes('einstellungen'))
      await a11y(a.page, seite, 'hell')
    }
    // Auf dem Handy bleibt auch die Antwort mit Zitat im sichtbaren Bereich (Nachrichten laufen nie aus dem Bild).
    await a.page.goto(`/chat/${chatId}`)
    await check(
      'mobil-zitat',
      'Chat (Handy): Nachricht mit Zitat bleibt innerhalb des Bildschirms',
      async () => {
        const kette = await a.page
          .getByTestId('reply-quote')
          .first()
          .evaluate((el) => {
            const out: string[] = []
            for (let n: Element | null = el; n && n !== document.body; n = n.parentElement) {
              const r = n.getBoundingClientRect()
              out.push(
                `${n.tagName.toLowerCase()}.${String(n.className).split(' ').slice(0, 3).join('.')} x=${Math.round(r.left)} w=${Math.round(r.width)}`,
              )
            }
            return out
          })
        const box = (await a.page.getByTestId('reply-quote').first().boundingBox())!
        expect(box.x, kette.join(' | ')).toBeGreaterThanOrEqual(0)
        expect(box.x + box.width, kette.join(' | ')).toBeLessThanOrEqual(MOBILE.width)
      },
    )
  } finally {
    // --- Ergebnis festhalten -------------------------------------------------------------------------------------------
    const rank: Record<string, number> = { critical: 0, serious: 1, moderate: 2, minor: 3 }
    axeFindings.sort(
      (x, y) => (rank[x.schwere] ?? 9) - (rank[y.schwere] ?? 9) || x.seite.localeCompare(y.seite),
    )
    writeFileSync(
      join(OUT, 'ergebnis.json'),
      JSON.stringify(
        {
          datum: new Date().toISOString(),
          schritte: checks,
          barrierefreiheit: axeFindings,
          bilder,
        },
        null,
        2,
      ),
    )
    for (const session of [a, b]) await session.context.close().catch(() => undefined)
    for (const account of accounts) await retireUser(request, account.headers)
  }

  const gescheitert = checks.filter((c) => !c.ok)
  expect(
    gescheitert,
    `Gescheiterte Schritte: ${gescheitert.map((c) => c.id).join(', ')}`,
  ).toHaveLength(0)
})
