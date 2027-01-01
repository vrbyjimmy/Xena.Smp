import { reactive } from 'vue'
import { ApiError, call, get, onNotLoggedIn, type SessionResponse, type SessionUser } from './api'

// Who is logged in. A login that ended keeps its page below the login form, so that nothing that was entered is lost.

const keepAliveInterval = 30_000

export const session = reactive<{ user: SessionUser | null; ended: boolean; loaded: boolean }>({ user: null, ended: false, loaded: false })

onNotLoggedIn(() => {
  if (session.user) {
    session.user = null
    session.ended = true
  }
})

/**
 * Runs calls that renew the login, one at a time in all tabs of the browser: the answer of a slower one would
 * bring back the cookie of before, e.g. that of the old password.
 */
export function exclusive<T>(work: () => Promise<T>): Promise<T> {
  return navigator.locks ? navigator.locks.request('xena-smp-session', work) : work()
}

function setUser(user: SessionUser | null): void {
  if (user && user.id === session.user?.id) {
    // opened or closed here meanwhile: an answer on its way does not know it yet
    user.helpExpanded = session.user.helpExpanded
  }

  session.user = user
  if (user) {
    session.ended = false
  }
}

/** Asks who is logged in; renews the login too. */
export async function loadSession(): Promise<void> {
  try {
    const response = await exclusive(() => get<SessionResponse>('/session'))
    if (session.ended && response.user && lastUserId && response.user.id !== lastUserId) {
      location.reload()
      return
    }

    setUser(response.user)
  } catch (e) {
    if (!(e instanceof ApiError && e.status === 401)) {
      throw e
    }
  } finally {
    session.loaded = true
    lastUserId = session.user?.id ?? lastUserId
  }
}

let lastUserId: string | undefined

async function logIn(path: string, body: unknown): Promise<boolean> {
  const response = await exclusive(() => call<SessionResponse>('POST', path, undefined, body))
  if (response.twoFactorRequired) {
    return true
  }

  if (session.ended && response.user?.id !== lastUserId) {
    // the page below is that of somebody else
    location.reload()
    return false
  }

  lastUserId = response.user?.id
  setUser(response.user)
  return false
}

/** Logs in; returns whether a code is needed too. */
export const logInWithPassword = (userName: string, password: string) => logIn('/session', { userName, password })

export const logInWithCode = (code: string) => logIn('/session/two-factor', { code })

export async function logOut(): Promise<void> {
  await exclusive(() => call('DELETE', '/session'))
  session.ended = false
  session.user = null
  lastUserId = undefined
}

let lastKeepAlive = Date.now()

/** Keeps the login of a user who does something, also when that needs no call, such as filling in a long form. */
export function keepAlive(): void {
  if (session.user && Date.now() - lastKeepAlive > keepAliveInterval) {
    lastKeepAlive = Date.now()
    loadSession().catch(() => undefined)
  }
}
