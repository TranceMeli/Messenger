import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { AxiosError } from 'axios'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { setLocale } from '@weeoo/i18n'
import type { AppReport, LocalMail } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  register: vi.fn(),
  login: vi.fn(),
  confirmEmail: vi.fn(),
  resendConfirmation: vi.fn(),
  forgotPassword: vi.fn(),
  resetPassword: vi.fn(),
  mailList: vi.fn(),
  mailClear: vi.fn(),
  appReports: vi.fn(),
  decideApp: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    auth: {
      register: mocks.register,
      login: mocks.login,
      logout: vi.fn(),
      confirmEmail: mocks.confirmEmail,
      resendConfirmation: mocks.resendConfirmation,
      forgotPassword: mocks.forgotPassword,
      resetPassword: mocks.resetPassword,
    },
    devMailbox: { list: mocks.mailList, clear: mocks.mailClear },
    moderation: { appReports: mocks.appReports, decideApp: mocks.decideApp },
  },
  apiClient: { refresh: vi.fn() },
}))

import AppModerationView from './AppModerationView.vue'
import CheckMailView from './CheckMailView.vue'
import ConfirmEmailView from './ConfirmEmailView.vue'
import DevMailboxView from './DevMailboxView.vue'
import ForgotPasswordView from './ForgotPasswordView.vue'
import LoginView from './LoginView.vue'
import RegisterView from './RegisterView.vue'
import ResetPasswordView from './ResetPasswordView.vue'
import { useAuthStore } from '@/stores/auth'

const problem = (status: number, data: Record<string, unknown>) =>
  new AxiosError('x', String(status), undefined, undefined, {
    status,
    data,
    statusText: '',
    headers: {},
    config: {} as never,
  })

async function mountView(component: object, path: string) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<p>Start</p>' } },
      { path: '/login', component: { template: '<p>Login</p>' } },
      { path: '/check-mail', name: 'check-mail', component: CheckMailView },
      { path: '/forgot-password', component: { template: '<p>Forgot</p>' } },
      { path: '/dev/mailbox', component: DevMailboxView },
      { path: '/confirm-email', component: { template: '<p>Confirm</p>' } },
      { path: '/register', component: { template: '<p>Register</p>' } },
      { path: '/test', component },
    ],
  })
  void router.push(path)
  await router.isReady()
  const wrapper = mount(component, {
    attachTo: document.body,
    global: { plugins: [pinia, router] },
  })
  await flushPromises()
  return { wrapper, router }
}

beforeEach(() => {
  document.body.innerHTML = ''
  vi.clearAllMocks()
  setLocale('de', { persist: false })
})

describe('Registrierung mit Bestätigung', () => {
  it('führt nach der Registrierung zur Seite „Postfach prüfen“, ohne Sitzung', async () => {
    mocks.register.mockResolvedValue({ confirmationRequired: true, email: 'mia@example.test' })
    const { wrapper, router } = await mountView(RegisterView, '/test')
    await wrapper.get('input[autocomplete="nickname"]').setValue('Mia')
    await wrapper.get('input[type="email"]').setValue('mia@example.test')
    await wrapper.get('input[type="password"]').setValue('Sup3rGeheimPasswort')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(router.currentRoute.value.name).toBe('check-mail')
    expect(router.currentRoute.value.query.email).toBe('mia@example.test')
    expect(useAuthStore().isAuthenticated).toBe(false)
  })

  it('zeigt die Adresse, das lokale Postfach und schickt die Mail auf Wunsch erneut', async () => {
    mocks.resendConfirmation.mockResolvedValue(undefined)
    const { wrapper } = await mountView(CheckMailView, '/test?email=mia@example.test')

    expect(wrapper.text()).toContain('mia@example.test')
    expect(wrapper.text()).toContain('keinen Mailserver')
    const link = wrapper.get('[data-testid="open-mailbox"]')
    expect(link.attributes('href')).toContain('/dev/mailbox')
    expect(link.attributes('href')).toContain('to=mia@example.test')

    await wrapper.get('[data-testid="resend"]').trigger('click')
    await flushPromises()

    expect(mocks.resendConfirmation).toHaveBeenCalledWith('mia@example.test')
    expect(wrapper.text()).toContain('Die Mail ist unterwegs.')
  })
})

describe('Anmeldung ohne bestätigte Adresse', () => {
  it('bietet die Mail erneut an und verlinkt „Passwort vergessen“', async () => {
    mocks.login.mockRejectedValue(
      problem(403, {
        title: 'Bitte bestätige zuerst deine E-Mail-Adresse.',
        code: 'EmailNotConfirmed',
      }),
    )
    mocks.resendConfirmation.mockResolvedValue(undefined)
    const { wrapper } = await mountView(LoginView, '/test')
    expect(wrapper.get('[data-testid="forgot-link"]').attributes('href')).toBe('/forgot-password')
    await wrapper.get('input[type="email"]').setValue('mia@example.test')
    await wrapper.get('input[type="password"]').setValue('Sup3rGeheimPasswort')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(wrapper.text()).toContain('Bitte bestätige zuerst deine E-Mail-Adresse.')
    await wrapper.get('[data-testid="resend-confirmation"]').trigger('click')
    await flushPromises()
    expect(mocks.resendConfirmation).toHaveBeenCalledWith('mia@example.test')
    expect(wrapper.text()).toContain('Die Mail ist unterwegs.')
  })

  it('zeigt bei anderen Fehlern keinen Knopf für die Mail', async () => {
    mocks.login.mockRejectedValue(
      problem(401, { title: 'E-Mail oder Passwort ist falsch.', code: 'InvalidCredentials' }),
    )
    const { wrapper } = await mountView(LoginView, '/test')
    await wrapper.get('input[type="email"]').setValue('mia@example.test')
    await wrapper.get('input[type="password"]').setValue('Sup3rGeheimPasswort')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(wrapper.find('[data-testid="not-confirmed"]').exists()).toBe(false)
  })
})

describe('Adresse bestätigen', () => {
  it('bestätigt mit dem Link und führt zur Anmeldung', async () => {
    mocks.confirmEmail.mockResolvedValue(undefined)
    const { wrapper } = await mountView(ConfirmEmailView, '/test?userId=u1&token=abc')

    expect(mocks.confirmEmail).toHaveBeenCalledWith('u1', 'abc')
    expect(wrapper.text()).toContain('Adresse bestätigt')
    expect(wrapper.get('[data-testid="to-login"]').attributes('href')).toBe('/login')
  })

  it('zeigt bei einem ungültigen Link das Formular für einen neuen', async () => {
    mocks.confirmEmail.mockRejectedValue(problem(400, { title: 'Der Link ist ungültig.' }))
    mocks.resendConfirmation.mockResolvedValue(undefined)
    const { wrapper } = await mountView(ConfirmEmailView, '/test?userId=u1&token=abc')

    expect(wrapper.text()).toContain('Der Link gilt nicht (mehr)')
    await wrapper.get('input[type="email"]').setValue('mia@example.test')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.resendConfirmation).toHaveBeenCalledWith('mia@example.test')
  })

  it('fragt den Server gar nicht erst, wenn der Link unvollständig ist', async () => {
    const { wrapper } = await mountView(ConfirmEmailView, '/test?userId=u1')

    expect(mocks.confirmEmail).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Der Link gilt nicht (mehr)')
  })

  it('prüft die Adresse für einen neuen Link', async () => {
    mocks.confirmEmail.mockRejectedValue(problem(400, {}))
    const { wrapper } = await mountView(ConfirmEmailView, '/test?userId=u1&token=abc')

    await wrapper.get('input[type="email"]').setValue('keine-adresse')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.resendConfirmation).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Bitte gib eine gültige E-Mail-Adresse ein.')
  })
})

describe('Passwort vergessen', () => {
  it('antwortet immer gleich und verrät nicht, ob es die Adresse gibt', async () => {
    mocks.forgotPassword.mockResolvedValue(undefined)
    const { wrapper } = await mountView(ForgotPasswordView, '/test')
    await wrapper.get('input[type="email"]').setValue('irgendwer@example.test')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.forgotPassword).toHaveBeenCalledWith('irgendwer@example.test')
    const done = wrapper.get('[data-testid="forgot-done"]').text()
    expect(done).toContain('Wenn es ein Konto mit dieser Adresse gibt')
    expect(wrapper.get('[data-testid="open-mailbox"]').attributes('href')).toContain('/dev/mailbox')
  })

  it('prüft die Adresse, bevor etwas gesendet wird', async () => {
    const { wrapper } = await mountView(ForgotPasswordView, '/test')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(mocks.forgotPassword).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('Bitte gib deine E-Mail-Adresse ein.')
  })
})

describe('Neues Passwort', () => {
  const fill = async (
    wrapper: Awaited<ReturnType<typeof mountView>>['wrapper'],
    password: string,
  ) => {
    await wrapper.get('input[type="password"]').setValue(password)
    await wrapper.get('form').trigger('submit')
    await flushPromises()
  }

  it('setzt das Passwort und führt zur Anmeldung', async () => {
    mocks.resetPassword.mockResolvedValue(undefined)
    const { wrapper } = await mountView(ResetPasswordView, '/test?userId=u1&token=abc')

    await fill(wrapper, 'Neues-Passwort-2026')

    expect(mocks.resetPassword).toHaveBeenCalledWith('u1', 'abc', 'Neues-Passwort-2026')
    expect(wrapper.text()).toContain('Passwort geändert')
    expect(wrapper.text()).toContain('auf allen Geräten abgemeldet')
  })

  it('zeigt Regeln des Servers am Feld, der Link bleibt benutzbar', async () => {
    mocks.resetPassword.mockRejectedValue(
      problem(400, {
        title: 'x',
        errors: { newPassword: ['Das Passwort braucht mindestens eine Ziffer.'] },
      }),
    )
    const { wrapper } = await mountView(ResetPasswordView, '/test?userId=u1&token=abc')

    await fill(wrapper, 'Abcdefghijkl1')

    expect(wrapper.text()).toContain('Das Passwort braucht mindestens eine Ziffer.')
    expect(wrapper.find('form').exists()).toBe(true)
  })

  it('prüft das Passwort schon im Browser', async () => {
    const { wrapper } = await mountView(ResetPasswordView, '/test?userId=u1&token=abc')

    await fill(wrapper, 'kurz')

    expect(mocks.resetPassword).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('mindestens 10 Zeichen')
  })

  it('zeigt bei einem ungültigen Link, wie man einen neuen bekommt', async () => {
    mocks.resetPassword.mockRejectedValue(problem(400, { title: 'Der Link ist ungültig.' }))
    const { wrapper } = await mountView(ResetPasswordView, '/test?userId=u1&token=abc')

    await fill(wrapper, 'Neues-Passwort-2026')

    expect(wrapper.text()).toContain('Der Link gilt nicht (mehr)')
    expect(wrapper.get('[data-testid="new-link"]').attributes('href')).toBe('/forgot-password')
  })

  it('zeigt ohne Link-Angaben sofort den Hinweis', async () => {
    const { wrapper } = await mountView(ResetPasswordView, '/test')

    expect(wrapper.find('form').exists()).toBe(false)
    expect(wrapper.text()).toContain('Der Link gilt nicht (mehr)')
  })

  it('erscheint auf Englisch, wenn Englisch gewählt ist', async () => {
    setLocale('en', { persist: false })
    const { wrapper } = await mountView(ResetPasswordView, '/test?userId=u1&token=abc')

    expect(wrapper.text()).toContain('Choose a new password')
  })
})

describe('Lokales Postfach', () => {
  const mail = (over: Partial<LocalMail> = {}): LocalMail => ({
    id: 'm1',
    to: 'mia@example.test',
    subject: 'Bestätige deine E-Mail-Adresse für WeeOo',
    body: 'Hallo Mia,\n\nhier der Link:\n\nhttp://localhost:5999/confirm-email?userId=u1&token=abc\n\nDanke.',
    kind: 'ConfirmEmail',
    createdAt: '2026-12-14T10:00:00',
    ...over,
  })

  it('listet Mails und macht den Link zu einem Link in dieser App, egal unter welcher Adresse sie läuft', async () => {
    mocks.mailList.mockResolvedValue([mail()])
    const { wrapper } = await mountView(DevMailboxView, '/test?to=mia@example.test')

    expect(mocks.mailList).toHaveBeenCalledWith('mia@example.test')
    expect(wrapper.text()).toContain('Bestätige deine E-Mail-Adresse für WeeOo')
    expect(wrapper.text()).toContain('An: mia@example.test')
    const link = wrapper.get('[data-testid="mail-link"]')
    expect(link.attributes('href')).toBe('/confirm-email?userId=u1&token=abc')
  })

  it('zeigt eine leere Liste', async () => {
    mocks.mailList.mockResolvedValue([])
    const { wrapper } = await mountView(DevMailboxView, '/test')

    expect(wrapper.find('[data-testid="mailbox-empty"]').exists()).toBe(true)
  })

  it('sagt, dass das Postfach aus ist, wenn der Server 404 antwortet', async () => {
    mocks.mailList.mockRejectedValue(problem(404, {}))
    const { wrapper } = await mountView(DevMailboxView, '/test')

    expect(wrapper.find('[data-testid="mailbox-off"]').exists()).toBe(true)
  })

  it('leert das Postfach und lädt neu', async () => {
    mocks.mailList.mockResolvedValueOnce([mail()]).mockResolvedValueOnce([])
    mocks.mailClear.mockResolvedValue(undefined)
    const { wrapper } = await mountView(DevMailboxView, '/test')

    await wrapper.get('[data-testid="mailbox-clear"]').trigger('click')
    await flushPromises()

    expect(mocks.mailClear).toHaveBeenCalled()
    expect(wrapper.find('[data-testid="mailbox-empty"]').exists()).toBe(true)
  })
})

describe('App-Moderation', () => {
  const report = (over: Partial<AppReport> = {}): AppReport => ({
    id: 'r1',
    groupId: 'g1',
    groupName: 'Wandergruppe',
    reportedUserId: 'u2',
    reportedName: 'Ben',
    reportedRole: 'Admin',
    reporterName: 'Mia',
    reason: 'Harassment',
    details: 'Beleidigt andere',
    status: 'Open',
    createdAt: '2026-12-14T10:00:00',
    canAct: true,
    messageText: null,
    messageSentAt: null,
    messageSource: null,
    ...over,
  })

  it('zeigt eskalierte Meldungen mit Gruppe und Melder', async () => {
    mocks.appReports.mockResolvedValue([report()])
    const { wrapper } = await mountView(AppModerationView, '/test')

    const text = wrapper.get('[data-testid="open-reports"]').text()
    expect(text).toContain('Ben')
    expect(text).toContain('Gruppe: Wandergruppe')
    expect(text).toContain('Gemeldet von Mia')
    expect(text).toContain('Beleidigt andere')
  })

  it('zeigt Nichtmitgliedern des Teams, dass die Seite nicht für sie ist (der Server antwortet 404)', async () => {
    mocks.appReports.mockRejectedValue(problem(404, {}))
    const { wrapper } = await mountView(AppModerationView, '/test')

    expect(wrapper.find('[data-testid="denied"]').exists()).toBe(true)
  })

  it('entscheidet nach einer Bestätigung mit Notiz', async () => {
    mocks.appReports
      .mockResolvedValueOnce([report()])
      .mockResolvedValueOnce([report({ status: 'Closed' })])
    mocks.decideApp.mockResolvedValue(undefined)
    const { wrapper } = await mountView(AppModerationView, '/test')

    await wrapper.get('[data-testid="warn"]').trigger('click')
    await flushPromises()
    expect(document.body.textContent).toContain('Ben verwarnen?')
    await wrapper.get('textarea').setValue('Erste Verwarnung')
    document.querySelector<HTMLButtonElement>('[data-testid="confirm"]')!.click()
    await flushPromises()

    expect(mocks.decideApp).toHaveBeenCalledWith('r1', 'Warn', 'Erste Verwarnung')
    expect(wrapper.text()).toContain('Ben wurde verwarnt.')
    expect(wrapper.find('[data-testid="decided-reports"]').exists()).toBe(true)
  })

  it('bietet bei eigenen Meldungen keine Entscheidung an', async () => {
    mocks.appReports.mockResolvedValue([report({ canAct: false })])
    const { wrapper } = await mountView(AppModerationView, '/test')

    expect(wrapper.find('[data-testid="warn"]').exists()).toBe(false)
    expect(wrapper.text()).toContain('kannst du nichts unternehmen')
  })

  it('zeigt eine leere Warteschlange', async () => {
    mocks.appReports.mockResolvedValue([])
    const { wrapper } = await mountView(AppModerationView, '/test')

    expect(wrapper.get('[data-testid="no-open"]').text()).toContain('Keine Meldungen gegen Admins')
  })
})
