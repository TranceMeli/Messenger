import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { WDialog, WToast } from './index'

describe('WDialog', () => {
  const open = (props = {}) =>
    mount(WDialog, {
      props: { open: true, title: 'Gruppe verlassen?', ...props },
      slots: {
        default: '<p>Folgen</p>',
        actions: '<button data-autofocus>Abbrechen</button><button>Verlassen</button>',
      },
      attachTo: document.body,
    })

  afterEach(() => {
    document.body.innerHTML = ''
  })

  it('renders nothing while closed', () => {
    expect(open({ open: false }).find('[role="dialog"]').exists()).toBe(false)
  })

  it('is a modal dialog named by its title', () => {
    const wrapper = open()
    const dialog = wrapper.get('[role="dialog"]')

    expect(dialog.attributes('aria-modal')).toBe('true')
    const titleId = dialog.attributes('aria-labelledby')!
    expect(document.getElementById(titleId)?.textContent).toBe('Gruppe verlassen?')
  })

  it('closes on Escape and on a click on the backdrop, but not on a click inside', async () => {
    const wrapper = open()

    await wrapper.get('[role="dialog"]').trigger('keydown', { key: 'Escape' })
    await wrapper.get('[data-testid="dialog-backdrop"]').trigger('click')
    await wrapper.get('[role="dialog"]').trigger('click')

    expect(wrapper.emitted('close')).toHaveLength(2)
  })

  it('moves focus to the preferred button and back to the opener afterwards', async () => {
    const opener = document.createElement('button')
    document.body.appendChild(opener)
    opener.focus()
    const wrapper = open({ open: false })

    await wrapper.setProps({ open: true })
    await flushPromises()
    expect(document.activeElement?.textContent).toBe('Abbrechen')

    await wrapper.setProps({ open: false })
    expect(document.activeElement).toBe(opener)
  })

  it('keeps Tab inside the dialog', async () => {
    const wrapper = open({ open: false })
    await wrapper.setProps({ open: true })
    const buttons = wrapper.findAll('button')
    ;(buttons[1]!.element as HTMLElement).focus()

    await wrapper.get('[role="dialog"]').trigger('keydown', { key: 'Tab' })
    expect(document.activeElement).toBe(buttons[0]!.element)

    await wrapper.get('[role="dialog"]').trigger('keydown', { key: 'Tab', shiftKey: true })
    expect(document.activeElement).toBe(buttons[1]!.element)
  })
})

describe('WToast', () => {
  afterEach(() => vi.useRealTimers())

  it('is announced politely as a status', () => {
    expect(mount(WToast, { props: { message: 'Gespeichert' } }).attributes('role')).toBe('status')
  })

  it('offers the action only when it has a label and reports clicks', async () => {
    const without = mount(WToast, { props: { message: 'x' } })
    expect(without.findAll('button')).toHaveLength(1)

    const wrapper = mount(WToast, { props: { message: 'x', actionLabel: 'Rückgängig' } })
    await wrapper.findAll('button')[0]!.trigger('click')

    expect(wrapper.text()).toContain('Rückgängig')
    expect(wrapper.emitted('action')).toHaveLength(1)
  })

  it('dismisses itself after its duration', () => {
    vi.useFakeTimers()
    const wrapper = mount(WToast, { props: { message: 'x', duration: 3000 } })

    vi.advanceTimersByTime(2999)
    expect(wrapper.emitted('dismiss')).toBeUndefined()
    vi.advanceTimersByTime(2)
    expect(wrapper.emitted('dismiss')).toHaveLength(1)
  })

  it('stays when the duration is 0', () => {
    vi.useFakeTimers()
    const wrapper = mount(WToast, { props: { message: 'x', duration: 0 } })

    vi.advanceTimersByTime(60_000)

    expect(wrapper.emitted('dismiss')).toBeUndefined()
  })
})
