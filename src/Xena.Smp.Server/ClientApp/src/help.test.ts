import { expect, test } from 'vitest'
import { helpOf, loadHelp } from './help'
import { parseMarkdown } from './markdown'
import { routes } from './router'

const explained = ['home', 'administration', 'logins', 'statistics', 'mails', 'database', 'system-information', 'system-message', 'tools', 'rest-api', 'reference-data']

test('every page has help, or says what it does itself', async () => {
  const names = routes.flatMap((r) => (r.name ? [String(r.name)] : []))
  expect(names.filter((n) => helpOf(n) === undefined)).toEqual(explained.toSorted((a, b) => names.indexOf(a) - names.indexOf(b)))
  const used = new Set(names.map(helpOf).filter((n) => n !== undefined))
  const files = Object.keys(import.meta.glob('./help/*.md')).map((f) => f.slice('./help/'.length, -'.md'.length))
  expect([...used].toSorted()).toEqual(files.toSorted())
  expect(helpOf('new-sml')).toBe('smls')
  expect(helpOf('job')).toBe('jobs')
  for (const name of used) {
    // no Markdown is left over that the pages do not know
    const text = parseMarkdown(await loadHelp(name)!()).flatMap((b) => ('items' in b ? b.items.flat() : b.content)).map((c) => ('text' in c && c.kind !== 'code' ? c.text : '')).join('')
    expect(text, name).not.toMatch(/[*`]|^#/)
  }
})
