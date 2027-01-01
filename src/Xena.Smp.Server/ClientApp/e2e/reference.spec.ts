import { expect, test } from './helpers'

// the fixture of the tests fails on any error of the console, what the Content-Security-Policy blocks included
test('the public page of the REST API shows each call and asks the server', async ({ page, request }, info) => {
  const others: string[] = []
  page.on('request', (r) => {
    if (!r.url().startsWith('https://localhost') && !/^(data|blob):/.test(r.url())) others.push(r.url())
  })
  await page.goto('/public/')
  await page.getByRole('link', { name: 'The reference of the REST API' }).click()
  await expect(page.getByRole('heading', { name: /REST API/, level: 1 })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Get a service group', exact: true }).first()).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth - innerWidth)).toBeLessThanOrEqual(0)
  await page.screenshot({ path: info.outputPath('reference.png') })

  await page.goto('/scalar/#tag/health/GET/smp-ready')
  const call = page.getByRole('button', { name: /Test Request/ }).and(page.locator('[aria-label*="smp-ready"], :has-text("smp-ready")')).first()
  await call.click()
  const answer = page.waitForResponse((r) => r.url().endsWith('/smp-ready'))
  await page.getByRole('dialog').getByRole('button', { name: /^Send/ }).first().click()
  expect((await answer).status()).toBe(200)
  await page.screenshot({ path: info.outputPath('call.png') })
  expect(others).toEqual([])

  const openApi = await request.get('/openapi/v1.json')
  expect((await openApi.json()).servers[0].url).toBe(new URL(page.url()).origin)
})
