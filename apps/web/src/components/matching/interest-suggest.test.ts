import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { AxiosError } from 'axios'

const mocks = vi.hoisted(() => ({
  interests: vi.fn(),
  mySuggestions: vi.fn(),
  suggestInterest: vi.fn(),
}))

vi.mock('@/services/api', () => ({
  api: {
    catalog: {
      interests: mocks.interests,
      goals: vi.fn(),
      mySuggestions: mocks.mySuggestions,
      suggestInterest: mocks.suggestInterest,
    },
  },
  apiClient: { refresh: vi.fn() },
}))

import { useMatchingStore } from '@/stores/matching'
import InterestSuggest from './InterestSuggest.vue'

const catalog = [
  { id: 1, key: 'kreativ', name: 'Kreativ', interests: [] },
  { id: 3, key: 'freizeit', name: 'Freizeit', interests: [] },
]

async function mountSuggest() {
  const pinia = createPinia()
  setActivePinia(pinia)
  useMatchingStore().interestCatalog = catalog
  const wrapper = mount(InterestSuggest, { global: { plugins: [pinia] } })
  await flushPromises()
  return wrapper
}

const open = (w: ReturnType<typeof mount>) => w.get('button[aria-expanded]').trigger('click')
const submit = async (w: ReturnType<typeof mount>, name: string) => {
  await w.get('input').setValue(name)
  await w.get('form').trigger('submit')
  await flushPromises()
}

describe('InterestSuggest', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    mocks.interests.mockResolvedValue(catalog)
    mocks.mySuggestions.mockResolvedValue([])
  })

  it('hides the form until asked and announces the state to assistive technology', async () => {
    const wrapper = await mountSuggest()

    expect(wrapper.find('form').exists()).toBe(false)
    expect(wrapper.get('button[aria-expanded]').attributes('aria-expanded')).toBe('false')

    await open(wrapper)

    expect(wrapper.find('form').exists()).toBe(true)
    expect(wrapper.get('button[aria-expanded]').attributes('aria-expanded')).toBe('true')
  })

  it('says upfront that a suggestion is private until others suggest it too', async () => {
    const wrapper = await mountSuggest()
    await open(wrapper)

    expect(wrapper.text()).toContain('erst nur für dich sichtbar')
  })

  it('does not allow an empty name', async () => {
    const wrapper = await mountSuggest()
    await open(wrapper)

    expect(wrapper.get('button[type="submit"]').attributes('disabled')).toBeDefined()
  })

  it('sends the chosen category and name and explains the pending state', async () => {
    mocks.suggestInterest.mockResolvedValue({
      outcome: 'Created',
      interest: { id: 20, key: 'brettspiele', name: 'Brettspiele' },
    })
    mocks.mySuggestions
      .mockResolvedValueOnce([])
      .mockResolvedValue([{ id: 20, categoryId: 3, name: 'Brettspiele' }])
    const wrapper = await mountSuggest()
    await open(wrapper)

    await wrapper.get('select').setValue('3')
    await submit(wrapper, 'Brettspiele')

    expect(mocks.suggestInterest).toHaveBeenCalledWith(3, 'Brettspiele')
    expect(wrapper.get('[role="status"]').text()).toContain('wird geprüft')
    expect(wrapper.get('[data-testid="my-suggestions"]').text()).toContain('Brettspiele')
    expect(wrapper.get('[data-testid="my-suggestions"]').text()).toContain('Wird geprüft')
    expect((wrapper.get('input').element as HTMLInputElement).value).toBe('')
  })

  it('uses the first category when none was changed', async () => {
    mocks.suggestInterest.mockResolvedValue({
      outcome: 'Created',
      interest: { id: 20, key: 'x', name: 'Origami' },
    })
    const wrapper = await mountSuggest()
    await open(wrapper)

    await submit(wrapper, 'Origami')

    expect(mocks.suggestInterest).toHaveBeenCalledWith(1, 'Origami')
  })

  it('reloads the catalog when the suggestion tipped the interest into approval', async () => {
    mocks.suggestInterest.mockResolvedValue({
      outcome: 'Approved',
      interest: { id: 20, key: 'bouldern', name: 'Bouldern' },
    })
    const wrapper = await mountSuggest()
    await open(wrapper)

    await submit(wrapper, 'Bouldern')

    expect(mocks.interests).toHaveBeenCalledOnce()
    expect(wrapper.get('[role="status"]').text()).toContain('für alle verfügbar')
  })

  it('points to the existing interest instead of creating a duplicate', async () => {
    mocks.suggestInterest.mockResolvedValue({
      outcome: 'AlreadyExists',
      interest: { id: 1, key: 'zeichnen', name: 'Zeichnen' },
    })
    const wrapper = await mountSuggest()
    await open(wrapper)

    await submit(wrapper, 'zeichnen')

    expect(wrapper.get('[role="status"]').text()).toContain('gibt es schon')
    expect(mocks.interests).not.toHaveBeenCalled()
  })

  it('tells people they already suggested it', async () => {
    mocks.suggestInterest.mockResolvedValue({
      outcome: 'AlreadyPending',
      interest: { id: 20, key: 'x', name: 'Origami' },
    })
    const wrapper = await mountSuggest()
    await open(wrapper)

    await submit(wrapper, 'Origami')

    expect(wrapper.get('[role="status"]').text()).toContain('schon vorgeschlagen')
  })

  it('shows the reason of the server at the field and keeps the text', async () => {
    mocks.suggestInterest.mockRejectedValue(
      new AxiosError('x', '400', undefined, undefined, {
        status: 400,
        data: {
          title: 'Bitte prüfe deine Eingaben.',
          errors: { Name: ['Dieser Name ist nicht möglich.'] },
        },
        statusText: '',
        headers: {},
        config: {} as never,
      }),
    )
    const wrapper = await mountSuggest()
    await open(wrapper)

    await submit(wrapper, 'Unpassend')

    expect(wrapper.text()).toContain('Dieser Name ist nicht möglich.')
    expect(wrapper.get('input').attributes('aria-invalid')).toBe('true')
    expect((wrapper.get('input').element as HTMLInputElement).value).toBe('Unpassend')
  })

  it('shows the limit message when too many are pending', async () => {
    mocks.suggestInterest.mockRejectedValue(
      new AxiosError('x', '409', undefined, undefined, {
        status: 409,
        data: { title: 'Du hast schon 5 Vorschläge, die noch geprüft werden.' },
        statusText: '',
        headers: {},
        config: {} as never,
      }),
    )
    const wrapper = await mountSuggest()
    await open(wrapper)

    await submit(wrapper, 'Noch eins')

    expect(wrapper.text()).toContain('schon 5 Vorschläge')
  })

  it('stays usable when the list of own suggestions cannot be loaded', async () => {
    mocks.mySuggestions.mockRejectedValue(new Error('offline'))
    const wrapper = await mountSuggest()

    expect(wrapper.find('[data-testid="my-suggestions"]').exists()).toBe(false)
    expect(wrapper.find('button[aria-expanded]').exists()).toBe(true)
  })
})
