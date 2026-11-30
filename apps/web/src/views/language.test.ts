import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import { locale, setLocale, STORAGE_KEY } from '@weeoo/i18n'
import type { Profile } from '@weeoo/models'

const mocks = vi.hoisted(() => ({
  getMine: vi.fn(),
  updateMine: vi.fn(),
  login: vi.fn(),
  register: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    profile: { getMine: mocks.getMine, updateMine: mocks.updateMine },
    auth: { login: mocks.login, register: mocks.register, logout: vi.fn() },
  },
  apiClient: { refresh: vi.fn() },
}))

import LanguageSwitch from '@/components/LanguageSwitch.vue'
import { reconcileLanguage } from '@/lib/language'
import LoginView from './LoginView.vue'
import RegisterView from './RegisterView.vue'
import { formatAgo, formatLastSeen } from '@/lib/time'
import { formatDayLabel, formatListTime } from '@/lib/chatFormat'
import { describeReason } from '@/lib/matchReasons'
import { catalogText } from '@/lib/catalog'
import { checkFile, formatBytes } from '@/lib/attachments'
import { getDeviceName } from '@/lib/device'
import { topicStyle } from '@/lib/topics'
import { reasonLabel } from '@/lib/reportReasons'
import { reactionName } from '@/lib/reactions'
import { roleName } from '@/lib/roles'
import { toFormError } from '@/lib/errors'
import { validate, registerSchema } from '@weeoo/validation'
import { useAuthStore } from '@/stores/auth'

const profile = (language: string): Profile => ({
  userId: 'u1',
  email: 'a@b.de',
  displayName: 'Mia',
  bio: null,
  avatarUrl: null,
  language,
  timeZone: 'Europe/Berlin',
  showBio: true,
  showLanguageAndTimeZone: false,
  showLastSeen: false,
})

beforeEach(() => {
  vi.clearAllMocks()
  localStorage.clear()
})
afterEach(() => setLocale('de', { persist: false }))

function mountWithRouter(component: object) {
  const pinia = createPinia()
  setActivePinia(pinia)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<p />' } },
      { path: '/register', component: { template: '<p />' } },
      { path: '/login', component: { template: '<p />' } },
    ],
  })
  return mount(component, { global: { plugins: [pinia, router] } })
}

describe('LanguageSwitch', () => {
  it('bietet Deutsch und English an und zeigt die gewählte Sprache', () => {
    const wrapper = mountWithRouter(LanguageSwitch)
    const options = wrapper.findAll('option').map((o) => o.text())
    expect(options).toEqual(['Deutsch', 'English'])
    expect((wrapper.get('select').element as HTMLSelectElement).value).toBe('de')
  })

  it('stellt ohne Anmeldung nur den Browser um und merkt sich die Wahl', async () => {
    const wrapper = mountWithRouter(LanguageSwitch)
    await wrapper.get('select').setValue('en')
    await flushPromises()
    expect(locale.value).toBe('en')
    expect(document.documentElement.lang).toBe('en')
    expect(localStorage.getItem(STORAGE_KEY)).toBe('en')
    expect(mocks.getMine).not.toHaveBeenCalled()
  })

  it('schreibt die Wahl bei Anmeldung ins Profil, wenn sie dort anders steht', async () => {
    const wrapper = mountWithRouter(LanguageSwitch)
    const auth = useAuthStore()
    auth.$patch({ status: 'authenticated' })
    mocks.getMine.mockResolvedValue(profile('de'))
    mocks.updateMine.mockResolvedValue(profile('en'))
    await wrapper.get('select').setValue('en')
    await flushPromises()
    expect(mocks.updateMine).toHaveBeenCalledWith(expect.objectContaining({ language: 'en' }))
  })

  it('ändert das Profil nicht, wenn die Sprache dort schon stimmt', async () => {
    const wrapper = mountWithRouter(LanguageSwitch)
    useAuthStore().$patch({ status: 'authenticated' })
    mocks.getMine.mockResolvedValue(profile('en'))
    await wrapper.get('select').setValue('en')
    await flushPromises()
    expect(mocks.updateMine).not.toHaveBeenCalled()
  })

  it('bleibt bei einem Fehler im Profil still und hält die Sprache im Browser', async () => {
    const wrapper = mountWithRouter(LanguageSwitch)
    useAuthStore().$patch({ status: 'authenticated' })
    mocks.getMine.mockRejectedValue(new Error('offline'))
    await wrapper.get('select').setValue('en')
    await flushPromises()
    expect(locale.value).toBe('en')
  })
})

describe('Abgleich mit dem Profil', () => {
  it('übernimmt in einem Browser ohne eigene Wahl die Sprache aus dem Profil', async () => {
    mocks.getMine.mockResolvedValue(profile('en'))

    await reconcileLanguage()

    expect(locale.value).toBe('en')
    expect(mocks.updateMine).not.toHaveBeenCalled()
  })

  it('lässt die eigene Wahl in diesem Browser gelten und schreibt sie ins Profil', async () => {
    setLocale('de')
    mocks.getMine.mockResolvedValue(profile('en'))
    mocks.updateMine.mockResolvedValue(profile('de'))

    await reconcileLanguage()

    expect(locale.value).toBe('de')
    expect(mocks.updateMine).toHaveBeenCalledWith(expect.objectContaining({ language: 'de' }))
  })

  it('ignoriert eine unbekannte Sprache im Profil', async () => {
    mocks.getMine.mockResolvedValue(profile('klingonisch'))

    await reconcileLanguage()

    expect(locale.value).toBe('de')
  })

  it('merkt sich bei der Registrierung die aktuelle Sprache als gewählt', async () => {
    setLocale('en', { persist: false })
    mocks.register.mockRejectedValue(new Error('stop'))
    const wrapper = mountWithRouter(RegisterView)
    await wrapper.get('input[autocomplete="nickname"]').setValue('Mia')
    await wrapper.get('input[type="email"]').setValue('mia@example.test')
    await wrapper.get('input[type="password"]').setValue('Sup3rGeheimPasswort')

    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(localStorage.getItem(STORAGE_KEY)).toBe('en')
  })
})

describe('Oberfläche auf Englisch', () => {
  it('zeigt die Anmeldeseite auf Englisch', () => {
    setLocale('en', { persist: false })
    const wrapper = mountWithRouter(LoginView)
    expect(wrapper.text()).toContain('Welcome back')
    expect(wrapper.text()).toContain('Log in')
    expect(wrapper.text()).not.toContain('Willkommen')
    expect(wrapper.text()).toContain('Sign up now')
  })

  it('wechselt die Seite ohne Neuladen, wenn die Sprache wechselt', async () => {
    const wrapper = mountWithRouter(RegisterView)
    expect(wrapper.text()).toContain('Konto erstellen')
    setLocale('en', { persist: false })
    await wrapper.vm.$nextTick()
    expect(wrapper.text()).toContain('Create account')
    expect(wrapper.text()).toContain('At least 10 characters')
  })

  it('übersetzt Validierungsmeldungen', () => {
    setLocale('en', { persist: false })
    const errors = validate({ displayName: '', email: 'x', password: 'abc' }, registerSchema)
    expect(errors.displayName).toBe('Please enter a display name.')
    expect(errors.email).toBe('Please enter a valid email address.')
    expect(errors.password).toBe('The password needs at least 10 characters.')
  })

  it('übersetzt allgemeine Fehlermeldungen', () => {
    setLocale('en', { persist: false })
    expect(toFormError(new Error('x')).message).toBe('An unexpected error occurred.')
  })
})

describe('Formate und Hilfstexte auf Englisch', () => {
  const now = new Date('2026-11-28T12:00:00Z')

  it('Zeitangaben', () => {
    setLocale('en', { persist: false })
    expect(formatAgo('2026-11-28T11:59:40Z', now)).toBe('just now')
    expect(formatAgo('2026-11-28T11:55:00Z', now)).toBe('5 min ago')
    expect(formatAgo('2026-11-28T09:00:00Z', now)).toBe('3 h ago')
    expect(formatAgo('2026-11-27T09:00:00Z', now)).toBe('1 day ago')
    expect(formatAgo('2026-11-24T09:00:00Z', now)).toBe('4 days ago')
    expect(formatLastSeen('2026-11-28T00:00:00Z', now)).toBe('online today')
    expect(formatLastSeen('2026-11-27T00:00:00Z', now)).toBe('last online yesterday')
    expect(formatLastSeen('2026-11-25T00:00:00Z', now)).toBe('last online 3 days ago')
    expect(formatLastSeen('2026-11-10T00:00:00Z', now)).toBe('last online over a week ago')
  })

  it('Chat-Zeiten und Tagestrenner', () => {
    setLocale('en', { persist: false })
    expect(formatListTime('2026-11-27T09:00:00Z', now)).toBe('Yesterday')
    expect(formatDayLabel('2026-11-28T09:00:00Z', now)).toBe('Today')
    expect(formatDayLabel('2026-11-27T09:00:00Z', now)).toBe('Yesterday')
    expect(formatDayLabel('2026-11-20T09:00:00Z', now)).toBe('20 November')
  })

  it('Zuordnungsgründe, Katalog, Rollen, Themen, Gründe, Reaktionen', () => {
    setLocale('en', { persist: false })
    expect(describeReason({ code: 'shared_interests', items: ['Gaming', 'Zeichnen'] })).toBe(
      'You are both interested in Gaming and Drawing.',
    )
    expect(describeReason({ code: 'similar_activity_times', items: ['Evening', 'Weekend'] })).toBe(
      'You are active at similar times: in the evening and on weekends.',
    )
    expect(describeReason({ code: 'group_size_fit', items: ['Small'] })).toBe(
      'The group is small, just as you wished.',
    )
    expect(catalogText('Gemeinsame Projekte')).toBe('Shared projects')
    expect(catalogText('Brettspiele')).toBe('Brettspiele')
    expect(roleName('Member')).toBe('Member')
    expect(topicStyle('Learning').label).toBe('Learning')
    expect(reasonLabel('HateSpeech')).toBe('Hate speech or discrimination')
    expect(reactionName('👍')).toBe('Thumbs up')
  })

  it('Dateien und Gerätenamen', () => {
    setLocale('en', { persist: false })
    expect(checkFile({ name: 'a.pdf', size: 0 })).toBe('The file is empty.')
    expect(checkFile({ name: 'a.exe', size: 10 })).toBe('This file type is not allowed.')
    expect(formatBytes(1536)).toBe('1.5 KB')
    expect(getDeviceName('Mozilla/5.0 (Windows NT 10.0) Firefox/130.0')).toBe('Firefox on Windows')
  })

  it('deutsche Formate bleiben unverändert', () => {
    expect(formatBytes(1536)).toBe('1,5 KB')
    expect(getDeviceName('Mozilla/5.0 (Windows NT 10.0) Firefox/130.0')).toBe('Firefox auf Windows')
  })
})
