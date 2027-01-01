import type { Page } from '@playwright/test'
import { adminName, createUser, expect, fillLogin, logIn, password, test, totp, waitForTimeSlot } from './helpers'

async function openMenu(page: Page) {
  const button = page.getByRole('button', { name: 'Menu' })
  if (await button.isVisible()) {
    await button.click()
  }
}

test('a wrong password is refused, and the address is kept by the login', async ({ page, browser }) => {
  const { name, remove } = await createUser(browser)
  await page.goto('./#/redirects')
  await fillLogin(page, name, 'wrong')
  await expect(page.getByRole('alert')).toBeVisible()
  await fillLogin(page, name, password)
  await expect(page.getByRole('heading', { name: 'Redirects' })).toBeVisible()
  await openMenu(page)
  await page.getByRole('button', { name: 'Log out' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Log out' }).click()
  await expect(page.getByLabel('User name')).toBeVisible()
  await page.reload()
  await expect(page.getByLabel('User name')).toBeVisible()
  await remove()
})

test('what was entered survives the end of the login', async ({ page, context }) => {
  await logIn(page)
  await page.goto('./#/service-groups/new')
  await page.getByLabel('Participant ID *', { exact: true }).fill('9915:kept')
  await context.clearCookies()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('Your login has ended.')).toBeVisible()
  await fillLogin(page, adminName, password)
  await expect(page.getByText('Your login has ended.')).toBeHidden()
  await expect(page.getByLabel('Participant ID *', { exact: true })).toHaveValue('9915:kept')

  // a page that could not be loaded is loaded after the login
  await page.goto('./#/')
  await page.getByRole('dialog').getByRole('button', { name: 'Leave' }).click()
  await context.clearCookies()
  await page.goto('./#/redirects')
  await fillLogin(page, adminName, password)
  await expect(page.getByRole('searchbox')).toBeVisible()
  await expect(page.getByText(/in total/)).toBeVisible()
})

test('the own password and the two-factor login', async ({ page, browser }) => {
  const { name, remove } = await createUser(browser)
  await logIn(page, name)
  await openMenu(page)
  await page.getByRole('link', { name }).click()
  const change = page.locator('form', { has: page.getByRole('button', { name: 'Change the password' }) })
  await change.getByLabel('Current password').fill(password)
  await change.getByLabel('New password', { exact: true }).fill('Another-Pass2')
  await change.getByLabel('New password again').fill('Another-Pass2')
  await change.getByRole('button').click()
  await expect(page.getByText('The password was changed.')).toBeVisible()

  const twoFactor = page.getByRole('form', { name: 'Two-factor login' })
  await twoFactor.getByLabel('Current password').fill('Another-Pass2')
  await twoFactor.getByRole('button', { name: 'Set it up' }).click()
  await expect(page.getByRole('img', { name: /QR code/ })).toBeVisible()
  const secret = (await page.locator('.secret').textContent())!
  await waitForTimeSlot()
  await page.getByLabel('Code', { exact: true }).fill(totp(secret, -1))
  await page.getByRole('button', { name: 'Turn it on' }).click()
  const recoveryCode = (await page.locator('.recovery-codes li').first().textContent())!
  await expect(page.getByText(/recovery codes are left/)).toBeVisible()

  await page.getByRole('button', { name: 'I have kept them' }).click()

  for (const code of [() => totp(secret), () => recoveryCode]) {
    await page.context().clearCookies()
    await page.goto('about:blank')
    await page.goto('./#/')
    await fillLogin(page, name, 'Another-Pass2')
    await page.getByLabel('Code', { exact: true }).fill('000000')
    await page.getByRole('button', { name: 'Confirm' }).click()
    await expect(page.getByRole('alert')).toBeVisible()
    await waitForTimeSlot()
    await page.getByLabel('Code', { exact: true }).fill(code())
    await page.getByRole('button', { name: 'Confirm' }).click()
    await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()
  }

  await page.goto('./#/account')
  await twoFactor.getByLabel('Current password').fill('Another-Pass2')
  await twoFactor.getByRole('button', { name: 'Turn it off' }).click()
  await expect(page.getByText('The two-factor login is off.')).toBeVisible()
  await remove()
})

test('the start of the site is for everybody and does not lead to the login', async ({ page }) => {
  const errors: string[] = []
  page.on('console', (m) => m.type() === 'error' && errors.push(m.text()))
  await page.goto('/')
  await expect(page).toHaveURL(/\/public\/$/)
  await expect(page.getByRole('heading', { name: 'Service Metadata Publisher' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'The operator of this test' })).toHaveAttribute('href', 'https://example.org/imprint')
  await expect(page.locator('header')).toHaveCSS('background-color', 'rgb(0, 67, 137)')
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
  await expect(page.locator('header')).toHaveText('Our own SMP')
  await expect(page.locator('footer')).toContainText(/Our own SMP \d+\.\d+\.\d+ \(build \w+\)/)
  await expect(page.locator('a[href*=admin]')).toHaveCount(0)
  const isShown = (selector: string) => page.locator(selector).evaluate((i: HTMLImageElement) => i.decode().then(() => i.naturalWidth > 0 && i.clientWidth > 0))
  expect(await isShown('header img')).toBe(true)
  await page.goto('/admin/')
  await expect(page.getByRole('heading', { name: 'Our own SMP administration' })).toBeVisible()
  await expect(page).toHaveTitle(/Our own SMP administration$/)
  expect(await isShown('.login .logo')).toBe(true)
  await page.getByRole('link', { name: 'About this server' }).click()
  await expect(page).toHaveURL(/\/public\/$/)
  expect(errors.filter((e) => !e.includes('401'))).toEqual([])
})
