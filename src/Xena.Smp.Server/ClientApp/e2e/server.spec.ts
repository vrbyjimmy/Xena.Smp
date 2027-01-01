import type { Page } from '@playwright/test'
import { adminName, expect, fillLogin, logIn, password, test } from './helpers'

const open = async (page: Page, path: string, heading: string) => {
  await page.goto('./#' + path)
  await expect(page.getByRole('heading', { name: heading, level: 1, exact: true })).toBeVisible()
}

test('an administrator ends the login of another browser', async ({ page, browser }) => {
  await logIn(page)
  const agent = 'Other browser ' + crypto.randomUUID()
  const context = await browser.newContext({ ignoreHTTPSErrors: true, userAgent: agent })
  const other = await context.newPage()
  await other.goto(new URL('./', page.url().split('#')[0]).href)
  await fillLogin(other, adminName, password)
  await expect(other.getByRole('heading', { name: 'Overview' })).toBeVisible()

  await open(page, '/logins', 'Logins')
  await page.getByRole('searchbox').fill(agent)
  const row = page.getByRole('row', { name: agent })
  await row.getByRole('button', { name: 'End' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'End it' }).click()
  await expect(page.getByText('Nothing was found.')).toBeVisible()
  await other.goto(other.url().split('#')[0] + '#/service-groups')
  await expect(other.getByLabel('User name')).toBeVisible()
  await context.close()
})

test('a log level is set and removed', async ({ page }, info) => {
  await logIn(page)
  await open(page, '/log-levels', 'Log levels')
  const logger = 'Xena.E2e.' + info.project.name
  await page.getByLabel('Loggers').fill('a b')
  await page.getByRole('button', { name: 'Set the level' }).click()
  await expect(page.getByLabel('Loggers')).toHaveAttribute('aria-invalid', 'true')
  await page.getByLabel('Loggers').fill(logger)
  await page.getByRole('combobox', { name: 'Level' }).selectOption('trace')
  await page.getByRole('button', { name: 'Set the level' }).click()
  const row = page.getByRole('row', { name: logger })
  await expect(row).toContainText('set here')
  await row.getByRole('button', { name: 'Remove' }).click()
  await expect(row).toHaveCount(0)
})

test('the tools encode texts and try ports', async ({ page }) => {
  await logIn(page)
  await open(page, '/tools', 'Tools')
  await page.getByLabel('Text', { exact: true }).fill('Žluťoučký')
  await page.getByRole('button', { name: 'Encode the text' }).click()
  await expect(page.getByRole('textbox', { name: 'Base64', exact: true })).toHaveValue('xb1sdcWlb3XEjWvDvQ==')
  await page.getByRole('textbox', { name: 'Base64', exact: true }).fill('%')
  await page.getByRole('button', { name: 'Decode the Base64' }).click()
  await expect(page.getByRole('alert')).toBeVisible()

  await page.getByLabel('Host *').fill('127.0.0.1')
  await page.getByLabel('Ports *').fill(new URL(page.url()).port + ', 1')
  await page.getByRole('button', { name: 'Try them' }).click()
  await expect(page.getByText('open', { exact: true })).toBeVisible()
  await expect(page.getByText('closed', { exact: true })).toBeVisible()
  await page.getByLabel('URL *').fill('x')
  await page.getByRole('button', { name: 'Call it' }).click()
  await expect(page.getByLabel('URL *')).toHaveAttribute('aria-invalid', 'true')
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0)
})

test('the system information and the statistics have what they say', async ({ page }) => {
  await logIn(page)
  await open(page, '/system-information', 'System information')
  await page.getByRole('searchbox').fill('Runtime')
  await expect(page.getByText(/^\.NET 11/).first()).toBeVisible()
  await open(page, '/statistics', 'Statistics')
  await expect(page.getByRole('heading', { name: 'Answered requests' })).toBeVisible()
  await expect(page.getByText('Read the log levels')).toBeVisible()
  await open(page, '/reference-data', 'Countries, currencies, languages and time zones')
  await page.getByLabel('List').selectOption('currencies')
  await page.getByRole('searchbox').fill('koruna')
  await expect(page.getByText('CZK')).toBeVisible()
})
