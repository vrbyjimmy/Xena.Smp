import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { call } from './api'
import { keepAlive, loadSession, logInWithPassword, logOut, session } from './session'

const user = { id: 'u1', userName: 'a' }
const respond = (status: number, body?: unknown) => new Response(body === undefined ? null : JSON.stringify(body), { status })
const notLoggedIn = () => respond(401, { errors: [{ code: 'NotLoggedIn', message: '' }] })
let fetchMock: ReturnType<typeof vi.fn<(url: string, init: RequestInit) => Promise<Response>>>

beforeEach(async () => {
  fetchMock = vi.fn()
  vi.stubGlobal('fetch', fetchMock)
  fetchMock.mockResolvedValueOnce(respond(200, { twoFactorRequired: false, user }))
  await loadSession()
})
afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

test('a login that ends keeps the page until the same user is back', async () => {
  expect(session.user?.id).toBe('u1')
  fetchMock.mockResolvedValueOnce(notLoggedIn())
  await call('GET', '/x').catch(() => undefined)
  expect([session.user, session.ended]).toEqual([null, true])
  fetchMock.mockResolvedValueOnce(respond(200, { twoFactorRequired: true, user: null }))
  expect(await logInWithPassword('a', 'b')).toBe(true)
  expect(session.ended).toBe(true)
  fetchMock.mockResolvedValueOnce(respond(200, { twoFactorRequired: false, user }))
  expect(await logInWithPassword('a', 'b')).toBe(false)
  expect([session.user?.id, session.ended]).toEqual(['u1', false])
})

test('a logout leaves no page', async () => {
  fetchMock.mockResolvedValueOnce(respond(204))
  await logOut()
  expect([session.user, session.ended]).toEqual([null, false])
})

test('the login is kept while the user does something, but not by each key', async () => {
  vi.useFakeTimers({ now: Date.now() + 60_000 })
  fetchMock.mockImplementation(async () => respond(200, { twoFactorRequired: false, user }))
  const before = fetchMock.mock.calls.length
  keepAlive()
  keepAlive()
  await vi.runAllTimersAsync()
  expect(fetchMock.mock.calls.length).toBe(before + 1)
})

test('an answer on its way does not close the help that was opened meanwhile', async () => {
  fetchMock.mockResolvedValueOnce(respond(200, { twoFactorRequired: false, user: { ...user, helpExpanded: false } }))
  const answer = loadSession()
  session.user!.helpExpanded = true
  await answer
  expect(session.user?.helpExpanded).toBe(true)
})
