import { expect, test, vi } from 'vitest'
import { loadSession, session } from './session'

test('an answer on its way does not close the help that was opened meanwhile', async () => {
  const user = { id: '1', userName: 'a', email: null, firstName: null, lastName: null, isAdministrator: false, twoFactorEnabled: false, recoveryCodeCount: 0, helpExpanded: false }
  vi.stubGlobal('fetch', async () => new Response(JSON.stringify({ twoFactorRequired: false, user }), { headers: { 'Content-Type': 'application/json' } }))
  await loadSession()
  expect(session.user?.helpExpanded).toBe(false)
  const answer = loadSession()
  session.user!.helpExpanded = true
  await answer
  expect(session.user?.helpExpanded).toBe(true)
  vi.unstubAllGlobals()
})
