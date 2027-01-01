import { enableAutoUnmount, mount } from '@vue/test-utils'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { defineComponent } from 'vue'
import { useRunning } from './running'

const answers: boolean[] = []
const ended = vi.fn()
enableAutoUnmount(afterEach)
beforeEach(() => {
  vi.useFakeTimers()
  ended.mockClear()
  answers.length = 0
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ sml: answers.shift() ?? false, directoryPush: false, import: false, export: false, bulkChange: false }), { status: 200, headers: { 'Content-Type': 'application/json' } })))
})
afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

const start = () => {
  let result!: ReturnType<typeof useRunning>
  mount(defineComponent({ setup: () => ((result = useRunning('sml', ended)), () => null) }))
  return result
}

test('a running job is asked for until it ends', async () => {
  answers.push(true, true, false)
  const { isRunning } = start()
  await vi.advanceTimersByTimeAsync(0)
  expect(isRunning.value).toBe(true)
  await vi.advanceTimersByTimeAsync(2000)
  expect(ended).not.toHaveBeenCalled()
  await vi.advanceTimersByTimeAsync(2000)
  expect(isRunning.value).toBe(false)
  expect(ended).toHaveBeenCalledOnce()
  await vi.advanceTimersByTimeAsync(10_000)
  expect(fetch).toHaveBeenCalledTimes(3)
})

test('a job that ended before it was asked for is noticed', async () => {
  const { started } = start()
  await vi.advanceTimersByTimeAsync(0)
  expect(ended).not.toHaveBeenCalled()
  await started()
  expect(ended).toHaveBeenCalledOnce()
})
