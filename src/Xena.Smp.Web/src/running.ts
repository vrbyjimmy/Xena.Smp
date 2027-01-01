import { onBeforeUnmount, onMounted, ref } from 'vue'
import { get, type RunningJobs } from './api'
import { reloadAfterLogin } from './form'

/** Whether a job runs on any node. Asks again while it does, and tells when it has ended. */
export function useRunning(name: keyof RunningJobs, onEnded: () => unknown, interval = 2000, isAllowed = true) {
  const isRunning = ref(false)
  let timer: ReturnType<typeof setTimeout> | undefined
  let isGone = false
  let hasFailed = false

  async function check() {
    clearTimeout(timer)
    let isNow = isRunning.value
    hasFailed = false
    try {
      isNow = (await get<RunningJobs>('/jobs/running'))[name]
    } catch {
      // the page tells it by its own calls
      hasFailed = true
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

  if (isAllowed) {
    onMounted(check)
    reloadAfterLogin(() => hasFailed, check)
  }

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
