import { onBeforeUnmount, onMounted, ref } from 'vue'
import { get, type RunningJobs } from './api'

/** Whether a job runs on any node. Asks again while it does, and tells when it has ended. */
export function useRunning(name: keyof RunningJobs, onEnded: () => unknown, interval = 2000) {
  const isRunning = ref(false)
  let timer: ReturnType<typeof setTimeout> | undefined
  let isGone = false

  async function check() {
    clearTimeout(timer)
    let isNow = isRunning.value
    try {
      isNow = (await get<RunningJobs>('/jobs/running'))[name]
    } catch {
      // the page tells it by its own calls
    }

    if (isGone) {
      return
    }

    const hasEnded = isRunning.value && !isNow
    isRunning.value = isNow
    if (isNow) {
      clearTimeout(timer)
      timer = setTimeout(check, interval)
    } else if (hasEnded) {
      await onEnded()
    }
  }

  onMounted(check)
  onBeforeUnmount(() => {
    isGone = true
    clearTimeout(timer)
  })

  /** To be called after the start of a job: also one that has ended already is noticed. */
  return {
    isRunning,
    started: () => {
      isRunning.value = true
      return check()
    },
  }
}
