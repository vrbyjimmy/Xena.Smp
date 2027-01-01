import { afterEach, expect, test, vi } from 'vitest'
import { ApiError, buildUrl, call, getAll, onNotLoggedIn } from './api'

afterEach(() => vi.unstubAllGlobals())

function answer(...responses: [number, string][]) {
  const mock = vi.fn(async (_url: string, _init?: RequestInit) => {
    const [status, text] = responses.shift()!
    return new Response(status === 204 ? null : text, { status })
  })
  vi.stubGlobal('fetch', mock)
  return mock
}

test('parameters are encoded and empty ones left out', () => {
  expect(buildUrl('/service-group', { id: 'a::b/c#d&e', search: '', page: undefined, skip: 0 })).toBe('../api/service-group?id=a%3A%3Ab%2Fc%23d%26e&skip=0')
})

test('a call sends the header that other sites can not, and JSON', async () => {
  const mock = answer([204, ''])
  expect(await call('PUT', '/x', undefined, { a: 1 })).toBeUndefined()
  const init = mock.mock.calls[0]![1]!
  expect(init.headers).toEqual({ 'X-Xena-Smp': '1', 'Content-Type': 'application/json' })
  expect(init.body).toBe('{"a":1}')
})

test('a refused call has the errors of the server', async () => {
  answer([409, '{"status":409,"errors":[{"code":"Outdated","message":"Changed"}]}'], [502, '<html>'])
  const error = (await call('PUT', '/x').catch((e: unknown) => e)) as ApiError
  expect([error.status, error.message, error.has('Outdated')]).toEqual([409, 'Changed', true])
  expect(((await call('GET', '/x').catch((e: unknown) => e)) as ApiError).message).toContain('502')
})

test('an unreachable server is told', async () => {
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new TypeError('failed')))
  expect(((await call('GET', '/x').catch((e: unknown) => e)) as ApiError).has('Unreachable')).toBe(true)
})

test('only the end of the login is told, not a wrong code', async () => {
  const listener = vi.fn()
  onNotLoggedIn(listener)
  answer([401, '{"errors":[{"code":"InvalidCode","message":""}]}'], [401, '{"errors":[{"code":"NotLoggedIn","message":""}]}'])
  await call('POST', '/session/two-factor').catch(() => undefined)
  expect(listener).not.toHaveBeenCalled()
  await call('GET', '/x').catch(() => undefined)
  expect(listener).toHaveBeenCalledOnce()
})

test('all pages of a list are read', async () => {
  const mock = answer([200, '{"items":[1,2],"totalCount":3}'], [200, '{"items":[3],"totalCount":3}'])
  expect(await getAll('/owners')).toEqual([1, 2, 3])
  expect(mock.mock.calls[1]![0]).toBe('../api/owners?skip=2&take=500')
})
