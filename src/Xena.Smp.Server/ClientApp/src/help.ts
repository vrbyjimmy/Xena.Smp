// The help of the pages: a file in the folder help for each, named as the page; it is loaded when it is opened.

const files = import.meta.glob<string>('./help/*.md', { query: '?raw', import: 'default' })

/** Pages that share the help of another one; that of a new or a single record is that of its list. */
const shared: Record<string, string> = {
  'new-outbound-migration': 'migrations',
  'new-inbound-migration': 'migrations',
  exports: 'exchange',
  roles: 'user-groups',
  'api-tokens': 'users',
}

export function helpOf(page: string): string | undefined {
  const name = page.replace(/^new-/, '')
  return [shared[page], page, name, name + 's'].find((n) => n !== undefined && `./help/${n}.md` in files)
}

/** Loads the help of a page; `undefined` when it has none. */
export function loadHelp(page: string): (() => Promise<string>) | undefined {
  const name = helpOf(page)
  return name === undefined ? undefined : files[`./help/${name}.md`]
}
