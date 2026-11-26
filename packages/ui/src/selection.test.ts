import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import { WChip, WOption, WSegmented, WStepProgress } from './index'

describe('WChip', () => {
  it('toggles and shows a check mark only when selected', async () => {
    const wrapper = mount(WChip, { props: { label: 'Gaming', modelValue: false } })

    expect(wrapper.attributes('aria-pressed')).toBe('false')
    expect(wrapper.find('svg').exists()).toBe(false)

    await wrapper.trigger('click')
    expect(wrapper.emitted('update:modelValue')?.[0]).toEqual([true])

    await wrapper.setProps({ modelValue: true })
    expect(wrapper.attributes('aria-pressed')).toBe('true')
    expect(wrapper.find('svg').exists()).toBe(true)
  })

  it('keeps a 44 px touch target', () => {
    expect(mount(WChip, { props: { label: 'x' } }).classes()).toContain('min-h-11')
  })
})

describe('WOption', () => {
  it('works as a checkbox with title and description', async () => {
    const wrapper = mount(WOption, {
      props: { title: 'Gemeinsame Projekte', description: 'Zusammen bauen', modelValue: false },
    })

    expect(wrapper.attributes('role')).toBe('checkbox')
    expect(wrapper.attributes('aria-checked')).toBe('false')
    expect(wrapper.text()).toContain('Zusammen bauen')

    await wrapper.trigger('click')
    expect(wrapper.emitted('update:modelValue')?.[0]).toEqual([true])
  })
})

describe('WSegmented', () => {
  const options = [
    { value: 'Small', label: 'Klein', hint: '3–5' },
    { value: 'Medium', label: 'Mittel', hint: '5–10' },
  ]

  it('is a radio group with exactly one checked option', () => {
    const wrapper = mount(WSegmented, {
      props: { options, label: 'Gruppengröße', modelValue: 'Medium' },
    })

    expect(wrapper.attributes('role')).toBe('radiogroup')
    expect(wrapper.attributes('aria-label')).toBe('Gruppengröße')
    const checked = wrapper.findAll('[aria-checked="true"]')
    expect(checked).toHaveLength(1)
    expect(checked[0]!.text()).toContain('Mittel')
  })

  it('emits the clicked value', async () => {
    const wrapper = mount(WSegmented, {
      props: { options, label: 'Gruppengröße', modelValue: 'Medium' },
    })

    await wrapper.findAll('[role="radio"]')[0]!.trigger('click')

    expect(wrapper.emitted('update:modelValue')?.[0]).toEqual(['Small'])
  })
})

describe('WStepProgress', () => {
  it('describes the progress in words and fills the finished steps', () => {
    const wrapper = mount(WStepProgress, { props: { current: 2, total: 3 } })

    expect(wrapper.attributes('aria-label')).toBe('Fortschritt: Schritt 2 von 3')
    const bars = wrapper.findAll('span')
    expect(bars.filter((b) => b.classes().includes('bg-primary'))).toHaveLength(2)
    expect(bars).toHaveLength(3)
  })
})
