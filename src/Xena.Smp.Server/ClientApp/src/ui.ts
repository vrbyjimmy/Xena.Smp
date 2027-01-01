import { reactive, shallowRef } from 'vue'
import { ApiError } from './api'

// Notices at the bottom of the page, and questions.

export interface Notice {
  id: number
  text: string
  isError: boolean
}

export const notices = reactive<Notice[]>([])

let lastNotice = 0

export function notify(text: string, isError = false): void {
  const id = ++lastNotice
  notices.push({ id, text, isError })
  if (!isError) {
    setTimeout(() => dismiss(id), 6000)
  }
}

export function dismiss(id: number): void {
  const i = notices.findIndex((n) => n.id === id)
  if (i >= 0) {
    notices.splice(i, 1)
  }
}

export function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}

/** Runs what a button does and tells why it failed. Returns whether it was done. */
export async function attempt(work: () => Promise<unknown>): Promise<boolean> {
  try {
    await work()
    return true
  } catch (e) {
    // the login form appears by itself
    if (!(e instanceof ApiError && e.has('NotLoggedIn'))) {
      notify(messageOf(e), true)
    }

    return false
  }
}

export interface Question {
  title: string
  text: string
  /** What the button that does it says. */
  action: string
  isDangerous?: boolean
  /** The text of a check box. */
  option?: string
  optionValue?: boolean
}

export interface Answer {
  option: boolean
}

export const question = shallowRef<(Question & { resolve: (answer: Answer | null) => void }) | null>(null)

/** Asks; the answer is `null` when the user does not want it. */
export function ask(q: Question): Promise<Answer | null> {
  question.value?.resolve(null)
  return new Promise((resolve) => {
    question.value = {
      ...q,
      resolve: (answer) => {
        question.value = null
        resolve(answer)
      },
    }
  })
}
