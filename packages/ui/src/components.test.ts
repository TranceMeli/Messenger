import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { WAlert, WAvatar, WButton, WInput, WToggle } from './index'

describe('WButton', () => {
  it('renders the slot and defaults to type=button', () => {
    const wrapper = mount(WButton, { slots: { default: 'Speichern' } })

    expect(wrapper.text()).toBe('Speichern')
    expect(wrapper.attributes('type')).toBe('button')
  })

  it('is disabled and busy while loading', () => {
    const wrapper = mount(WButton, { props: { loading: true }, slots: { default: 'Senden' } })

    expect(wrapper.attributes('disabled')).toBeDefined()
    expect(wrapper.attributes('aria-busy')).toBe('true')
  })

  it('uses the primary honey styling by default', () => {
    expect(mount(WButton).classes()).toContain('bg-primary')
  })
})

describe('WInput', () => {
  it('connects label and input and supports v-model', async () => {
    const wrapper = mount(WInput, { props: { label: 'E-Mail', modelValue: '' } })

    const input = wrapper.get('input')
    const label = wrapper.get('label')
    expect(label.attributes('for')).toBe(input.attributes('id'))

    await input.setValue('a@b.de')
    expect(wrapper.emitted('update:modelValue')?.[0]).toEqual(['a@b.de'])
  })

  it('announces errors accessibly', () => {
    const wrapper = mount(WInput, { props: { label: 'E-Mail', error: 'Ungültig' } })

    const input = wrapper.get('input')
    expect(input.attributes('aria-invalid')).toBe('true')
    const errorId = input.attributes('aria-describedby')
    expect(wrapper.get(`[id="${errorId}"]`).text()).toBe('Ungültig')
  })
})

describe('WToggle', () => {
  it('toggles aria-checked on click', async () => {
    const wrapper = mount(WToggle, { props: { label: 'Zuletzt online', modelValue: false } })

    expect(wrapper.attributes('role')).toBe('switch')
    expect(wrapper.attributes('aria-checked')).toBe('false')

    await wrapper.trigger('click')
    expect(wrapper.emitted('update:modelValue')?.[0]).toEqual([true])
  })
})

describe('WAvatar', () => {
  it('shows initials and is round for people', () => {
    const wrapper = mount(WAvatar, { props: { name: 'Melanie Schadl' } })

    expect(wrapper.text()).toBe('MS')
    expect(wrapper.classes()).toContain('rounded-full')
    expect(wrapper.attributes('aria-label')).toBe('Melanie Schadl')
  })

  it('is a rounded square for groups', () => {
    const wrapper = mount(WAvatar, { props: { name: 'Pixel Pinsel', shape: 'rounded' } })

    expect(wrapper.classes()).toContain('rounded-lg')
  })

  it('picks the same color variant for the same name', () => {
    const a = mount(WAvatar, { props: { name: 'Tom' } })
      .classes()
      .join(' ')
    const b = mount(WAvatar, { props: { name: 'Tom' } })
      .classes()
      .join(' ')

    expect(a).toBe(b)
  })
})

describe('WAvatar with custom colors', () => {
  it('uses the given background and foreground instead of the honey/navy variant', () => {
    const wrapper = mount(WAvatar, {
      props: {
        name: 'Pixel Pinsel',
        shape: 'rounded',
        background: '#9865d8',
        foreground: '#ffffff',
      },
    })

    const style = wrapper.attributes('style') ?? ''
    expect(style).toContain('background-color: rgb(152, 101, 216)')
    expect(style).toContain('color: rgb(255, 255, 255)')
    expect(wrapper.classes()).not.toContain('bg-navy-800')
    expect(wrapper.classes()).not.toContain('bg-honey-300')
  })
})

describe('WAlert', () => {
  it('uses role=alert for errors and role=status otherwise', () => {
    expect(mount(WAlert, { slots: { default: 'x' } }).attributes('role')).toBe('alert')
    expect(
      mount(WAlert, { props: { variant: 'success' }, slots: { default: 'x' } }).attributes('role'),
    ).toBe('status')
  })
})
