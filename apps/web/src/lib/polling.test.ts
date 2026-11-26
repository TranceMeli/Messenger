import { mount } from '@vue/test-utils'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { usePolling } from './polling'

function host(task: () => Promise<boolean>, interval = 1000) {
  let api!: ReturnType<typeof usePolling>
  const wrapper = mount(
    defineComponent({
      setup() {
        api = usePolling(task, interval)
        return () => h('div')
      },
    }),
  )
  return { wrapper, api }
}

describe('usePolling', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('calls the task at every interval after start', async () => {
    const task = vi.fn().mockResolvedValue(true)
    const { api } = host(task)

    api.start()
    await vi.advanceTimersByTimeAsync(3100)

    expect(task).toHaveBeenCalledTimes(3)
  })

  it('does nothing before it is started', async () => {
    const task = vi.fn().mockResolvedValue(true)
    host(task)

    await vi.advanceTimersByTimeAsync(5000)

    expect(task).not.toHaveBeenCalled()
  })

  it('stops by itself when the task returns false', async () => {
    const task = vi.fn().mockResolvedValue(false)
    const { api } = host(task)

    api.start()
    await vi.advanceTimersByTimeAsync(5000)

    expect(task).toHaveBeenCalledTimes(1)
  })

  it('keeps going after an error', async () => {
    const task = vi.fn().mockRejectedValueOnce(new Error('offline')).mockResolvedValue(true)
    const { api } = host(task)

    api.start()
    await vi.advanceTimersByTimeAsync(2100)

    expect(task).toHaveBeenCalledTimes(2)
  })

  it('never runs two calls at the same time', async () => {
    let release: (value: boolean) => void = () => {}
    const task = vi
      .fn()
      .mockImplementation(() => new Promise<boolean>((resolve) => (release = resolve)))
    const { api } = host(task)

    api.start()
    await vi.advanceTimersByTimeAsync(3100)
    expect(task).toHaveBeenCalledTimes(1)

    release(true)
    await vi.advanceTimersByTimeAsync(1000)
    expect(task).toHaveBeenCalledTimes(2)
  })

  it('stops when the component is removed', async () => {
    const task = vi.fn().mockResolvedValue(true)
    const { wrapper, api } = host(task)
    api.start()

    wrapper.unmount()
    await vi.advanceTimersByTimeAsync(5000)

    expect(task).not.toHaveBeenCalled()
  })
})
