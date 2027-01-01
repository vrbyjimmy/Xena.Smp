import { readdirSync, readFileSync } from 'node:fs'
import { join } from 'node:path'
import { expect, test } from 'vitest'

// The pages follow the font size of the browser: no length in pixels anywhere.
test('no length is in pixels', () => {
  const files = readdirSync('src', { recursive: true, encoding: 'utf8' }).filter((f) => /\.(vue|css|ts)$/.test(f) && !f.endsWith('.test.ts'))
  expect(files.length).toBeGreaterThan(20)
  const found = files.filter((f) => /\d(\.\d+)?px\b/.test(readFileSync(join('src', f), 'utf8')))
  expect(found).toEqual([])
})
