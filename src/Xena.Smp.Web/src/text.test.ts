import { expect, test } from 'vitest'
import { formatDate, formatPeriod, getValidity, orNull, plural, splitIdentifier } from './text'

test('an identifier is split at the first separator', () => {
  expect(splitIdentifier('busdox-docid-qns::urn:x::Invoice##1::2.1')).toEqual({ scheme: 'busdox-docid-qns', value: 'urn:x::Invoice##1::2.1' })
  expect(splitIdentifier('9915:test')).toEqual({ scheme: null, value: '9915:test' })
})

test('the validity ends at the start of the last day', () => {
  const now = new Date('2026-06-01T00:00:00Z')
  expect(getValidity(null, null, now)).toBe('valid')
  expect(getValidity('2026-06-01', '2026-06-02', now)).toBe('valid')
  expect(getValidity('2026-06-02', null, now)).toBe('future')
  expect(getValidity(null, '2026-06-01', now)).toBe('ended')
})

test('texts', () => {
  expect(formatDate('2026-02-01')).toBe('01 Feb 2026')
  expect(formatPeriod(null, null)).toBe('unlimited')
  expect(formatPeriod('2026-02-01', null)).toBe('01 Feb 2026 – …')
  expect([plural(1, 'endpoint'), plural(2, 'endpoint')]).toEqual(['1 endpoint', '2 endpoints'])
  expect([orNull(' '), orNull(null), orNull('a')]).toEqual([null, null, 'a'])
})
