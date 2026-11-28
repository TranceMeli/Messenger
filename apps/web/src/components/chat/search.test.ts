import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createMemoryHistory, createRouter } from 'vue-router'
import type { SearchResult } from '@weeoo/models'

const mocks = vi.hoisted(() => ({ query: vi.fn() }))

vi.mock('@/services/api', () => ({ api: { search: { query: mocks.query } } }))

import ChatSearch from './ChatSearch.vue'
import { clearRecentSearches, recentSearches, rememberSearch } from '@/lib/recentSearches'

const result = (overrides: Partial<SearchResult> = {}): SearchResult => ({
  query: 'wandern',
  chats: [],
  messages: [],
  hasMore: false,
  ...overrides,
})

const hit = {
  conversationId: 'c1',
  conversationType: 'Group' as const,
  conversationTitle: 'Wandern',
  seq: 12,
  messageId: 'm1',
  senderId: 'u2',
  senderName: 'Bea',
  isMine: false,
  createdAt: '2026-11-25T08:00:00Z',
  snippet: [
    { text: 'Am Samstag gehen wir ', match: false },
    { text: 'wandern', match: true },
    { text: ' <b>fett</b>', match: false },
  ],
  attachmentFileName: null,
  isArchived: false,
}

async function mountSearch(scope: 'all' | 'groups' | 'direct' = 'all') {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/chat/:id', component: { template: '<div />' } },
    ],
  })
  const wrapper = mount(ChatSearch, {
    props: { scope },
    global: { plugins: [router] },
    attachTo: document.body,
  })
  await router.push('/')
  await router.isReady()
  return { wrapper, router }
}

async function type(wrapper: Awaited<ReturnType<typeof mountSearch>>['wrapper'], text: string) {
  await wrapper.get('[data-testid="search-input"]').setValue(text)
  await vi.advanceTimersByTimeAsync(350)
  await flushPromises()
}

describe('ChatSearch', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    mocks.query.mockReset()
    clearRecentSearches()
    sessionStorage.clear()
  })
  afterEach(() => {
    vi.useRealTimers()
    document.body.innerHTML = ''
  })

  it('zeigt erst nach einer kurzen Pause Treffer und fragt nicht bei jedem Zeichen', async () => {
    mocks.query.mockResolvedValue(result({ messages: [hit] }))
    const { wrapper } = await mountSearch()

    await wrapper.get('[data-testid="search-input"]').setValue('wa')
    await wrapper.get('[data-testid="search-input"]').setValue('wan')
    await wrapper.get('[data-testid="search-input"]').setValue('wand')
    expect(mocks.query).not.toHaveBeenCalled()
    await vi.advanceTimersByTimeAsync(350)
    await flushPromises()

    expect(mocks.query).toHaveBeenCalledTimes(1)
    expect(mocks.query.mock.calls[0]?.[0]).toBe('wand')
    expect(wrapper.find('[data-testid="message-hit-12"]').exists()).toBe(true)
  })

  it('fragt nicht, solange der Begriff zu kurz ist, und sagt es', async () => {
    const { wrapper } = await mountSearch()

    await type(wrapper, 'a')

    expect(mocks.query).not.toHaveBeenCalled()
    expect(wrapper.get('[data-testid="search-short"]').text()).toContain('mindestens zwei')
  })

  it('hebt den Treffer mit mark hervor und setzt Nachrichtentext nie als HTML ein', async () => {
    mocks.query.mockResolvedValue(result({ messages: [hit] }))
    const { wrapper } = await mountSearch()

    await type(wrapper, 'wandern')

    const snippet = wrapper.get('[data-testid="hit-snippet"]')
    expect(snippet.get('mark').text()).toBe('wandern')
    expect(snippet.find('b').exists()).toBe(false)
    expect(snippet.text()).toContain('<b>fett</b>')
  })

  it('führt ein Treffer zur Nachricht (Nummer im Link) und merkt sich den Begriff', async () => {
    mocks.query.mockResolvedValue(result({ messages: [hit] }))
    const { wrapper, router } = await mountSearch()
    await type(wrapper, 'wandern')

    await wrapper.get('[data-testid="message-hit-12"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.fullPath).toBe('/chat/c1?m=12')
    expect(recentSearches).toEqual(['wandern'])
  })

  it('führt ein Chat-Treffer zum Chat', async () => {
    mocks.query.mockResolvedValue(
      result({
        chats: [
          {
            conversationId: 'c9',
            type: 'Group',
            title: 'Bergfreunde',
            topic: null,
            groupId: 'g',
            isArchived: true,
          },
        ],
      }),
    )
    const { wrapper, router } = await mountSearch()
    await type(wrapper, 'berg')

    expect(wrapper.get('[data-testid="search-chats"]').text()).toContain('Archiviert')
    await wrapper.get('[data-testid="chat-hit-c9"]').trigger('click')
    await flushPromises()

    expect(router.currentRoute.value.fullPath).toBe('/chat/c9')
  })

  it('sagt, wenn es nichts gibt, und weist auf mehr Treffer hin', async () => {
    mocks.query.mockResolvedValueOnce(result())
    const { wrapper } = await mountSearch()
    await type(wrapper, 'nichts')
    expect(wrapper.get('[data-testid="search-empty"]').text()).toContain('Keine Treffer')

    mocks.query.mockResolvedValueOnce(result({ messages: [hit], hasMore: true }))
    await type(wrapper, 'wandern')
    expect(wrapper.find('[data-testid="search-more"]').exists()).toBe(true)
  })

  it('zeigt einen Fehler des Servers, ohne abzustürzen', async () => {
    mocks.query.mockRejectedValue(new Error('kaputt'))
    const { wrapper } = await mountSearch()

    await type(wrapper, 'wandern')

    expect(wrapper.find('[data-testid="search-error"]').exists()).toBe(true)
  })

  it('lässt eine ältere Antwort eine neuere Eingabe nicht überschreiben', async () => {
    let resolveFirst: (v: SearchResult) => void = () => {}
    mocks.query.mockImplementationOnce(() => new Promise<SearchResult>((r) => (resolveFirst = r)))
    mocks.query.mockResolvedValueOnce(
      result({ query: 'zweite', chats: [], messages: [{ ...hit, seq: 99 }] }),
    )
    const { wrapper } = await mountSearch()

    await type(wrapper, 'erste')
    await type(wrapper, 'zweite')
    resolveFirst(result({ messages: [{ ...hit, seq: 1 }] }))
    await flushPromises()

    expect(wrapper.find('[data-testid="message-hit-99"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="message-hit-1"]').exists()).toBe(false)
  })

  it('reicht den Filter als Bereich weiter', async () => {
    mocks.query.mockResolvedValue(result())
    const { wrapper } = await mountSearch('direct')

    await type(wrapper, 'hallo')

    expect(mocks.query.mock.calls[0]?.[1]).toBe('direct')
  })

  it('zeigt den Verlauf bei leerem Feld, übernimmt einen Eintrag und löscht einzelne', async () => {
    rememberSearch('kuchen')
    rememberSearch('wandern')
    mocks.query.mockResolvedValue(result())
    const { wrapper } = await mountSearch()

    await wrapper.get('[data-testid="search-input"]').trigger('focus')
    const recent = wrapper.get('[data-testid="recent-searches"]')
    expect(recent.text()).toContain('wandern')
    expect(recentSearches).toEqual(['wandern', 'kuchen'])

    await recent.findAll('button')[0]!.trigger('click')
    expect((wrapper.get('[data-testid="search-input"]').element as HTMLInputElement).value).toBe(
      'wandern',
    )
  })

  it('meldet, ob sie etwas anzeigt, damit die Liste Platz macht', async () => {
    const { wrapper } = await mountSearch()
    expect(wrapper.emitted('active')?.at(-1)).toEqual([false])

    await wrapper.get('[data-testid="search-input"]').trigger('focus')
    expect(wrapper.emitted('active')?.at(-1)).toEqual([true])
  })

  it('Escape leert erst das Feld', async () => {
    mocks.query.mockResolvedValue(result())
    const { wrapper } = await mountSearch()
    await type(wrapper, 'hallo')

    await wrapper.get('[data-testid="search-input"]').trigger('keydown', { key: 'Escape' })

    expect((wrapper.get('[data-testid="search-input"]').element as HTMLInputElement).value).toBe('')
  })
})

describe('recentSearches', () => {
  beforeEach(() => {
    clearRecentSearches()
    sessionStorage.clear()
  })

  it('hält höchstens sechs, ohne Doppelte (Groß/Klein egal), neueste zuerst', () => {
    for (const q of ['a1', 'b2', 'c3', 'd4', 'e5', 'f6', 'g7']) rememberSearch(q)
    rememberSearch('  E5 ')

    expect(recentSearches).toEqual(['E5', 'g7', 'f6', 'd4', 'c3', 'b2'])
  })

  it('ignoriert leere Begriffe und liegt nur im sessionStorage', () => {
    rememberSearch('   ')
    rememberSearch('hallo')

    expect(recentSearches).toEqual(['hallo'])
    expect(sessionStorage.getItem('weeoo.recentSearches')).toBe('["hallo"]')
    expect(localStorage.getItem('weeoo.recentSearches')).toBeNull()
  })
})
