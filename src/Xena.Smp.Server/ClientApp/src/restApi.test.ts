import { readFileSync } from 'node:fs'
import { expect, test } from 'vitest'
import { decodeBase64, encodeBase64 } from './base64'
import { management, queries } from './restApi'
import { readReferenceData } from './referenceData'

test('the page of the REST API has the calls of the README', () => {
  const readme = readFileSync('../../../README.md', 'utf8').replaceAll('\r\n', '\n')
  const rows = (start: string, from = 0) => readme.slice(readme.indexOf(start, from)).split('\n\n')[0]!.split('\n').slice(2).map((r) => r.replaceAll('`', ''))
  const writing = rows('| Call | Who |', readme.indexOf('### The writing REST API'))
  expect(management.map((c) => `| ${c.calls} | ${c.who} |`)).toEqual(writing)
  const reading = rows('| Query | Peppol SMP 1')
  expect(queries).toHaveLength(reading.length)
  queries.forEach((q, i) => expect(reading[i]).toContain(q.calls.split(', OASIS')[0]!.split(': ')[1]))
})

test('Base64 of any text, and back from that for URLs', () => {
  expect(encodeBase64('příliš 🐎')).toBe('cMWZw61sacWhIPCfkI4=')
  expect(decodeBase64('cMWZw61s\nacWhIPCfkI4')).toBe('příliš 🐎')
  expect(decodeBase64('Pz8_')).toBe('???')
  expect(() => decodeBase64('/w==')).toThrow()
  expect(() => decodeBase64('%')).toThrow()
})

test('the reference data has names for its codes', () => {
  const find = (kind: Parameters<typeof readReferenceData>[0], code: string) => readReferenceData(kind).find((r) => r.code === code)?.name
  expect(find('countries', 'CZ')).toMatch(/Czech/)
  expect(find('countries', 'XX')).toBeUndefined()
  expect(find('currencies', 'CZK')).toBe('Czech Koruna')
  expect(find('languages', 'cs')).toBe('Czech')
  expect(find('time-zones', 'Europe/Prague')).toMatch(/Central European/)
})
