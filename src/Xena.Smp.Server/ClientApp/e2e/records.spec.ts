import { api, billing, certificate, createServiceGroup, createUser, expect, invoice, logIn, newBusinessCard, newEndpoint, newId, test } from './helpers'

test('a service group is created, gets an endpoint and is deleted', async ({ page }) => {
  await logIn(page)
  const value = '9915:e2e-' + newId()
  await page.getByRole('link', { name: 'New service group' }).click()
  await page.getByLabel('Participant ID *', { exact: true }).fill(value)
  await page.getByRole('button', { name: 'Add a custom property' }).click()
  await page.getByLabel('Name', { exact: true }).fill('hr.oib')
  await page.getByLabel('Value', { exact: true }).fill('1')
  await page.getByRole('button', { name: 'Save' }).click()
  const wrong = page.getByLabel('Value', { exact: true })
  await expect(wrong).toHaveAttribute('aria-invalid', 'true')
  await expect(wrong).toBeFocused()
  await wrong.fill('12345678901')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'Service group', exact: true })).toBeVisible()
  const id = 'iso6523-actorid-upis::' + value
  await expect(page.locator('.subtitle')).toHaveText(id)

  // an endpoint for it: everything that is missing is told at once
  await page.getByRole('link', { name: 'New endpoint' }).click()
  await expect(page.getByLabel('Service group *')).toHaveValue(id)
  await page.getByLabel('of its own').check()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('[aria-invalid=true]')).toHaveCount(6)
  await page.getByLabel('Document type ID *', { exact: true }).fill(invoice)
  await page.getByLabel('Process ID *', { exact: true }).fill(billing)
  await page.getByLabel('URL *').fill('https://ap.example.org/as4')
  await page.getByLabel('Certificate *').fill(certificate())
  await page.getByLabel('Description *').fill('Test')
  await page.getByLabel('Technical contact *').fill('help@example.org')
  await page.getByLabel('Valid from').fill('2026-01-01')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'Endpoint', exact: true })).toBeVisible()
  await expect(page.getByText('CN=localhost').first()).toBeVisible()

  // a half date is no "unlimited", and the focus comes back from a question
  await page.getByLabel('Valid to').focus()
  await page.keyboard.press('1')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('The date is not complete')).toBeVisible()
  await expect(page.getByLabel('Valid to')).toBeFocused()
  await page.getByLabel('Valid to').fill('2030-01-01')
  await page.getByLabel('Valid to').fill('')
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel' }).click()
  await expect(page.getByRole('button', { name: 'Delete' })).toBeFocused()

  // changed by somebody else meanwhile
  await page.getByLabel('Description *').fill('Changed')
  const query = new URLSearchParams(page.url().split('?')[1])
  const { id: _, serviceGroupId: __, documentType: ___, process: ____, transportProfile: _____, accessPoint: ______, certificateInfo: _______, ...values } = await api(page, 'GET', `/endpoint?${query}`)
  await api(page, 'PUT', `/endpoint?${query}`, { ...values, description: 'By another' })
  await page.getByRole('button', { name: 'Save' }).click()
  await page.getByRole('button', { name: 'Load again' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Load again' }).click()
  await expect(page.getByLabel('Description *')).toHaveValue('By another')
  await page.getByLabel('Description *').fill('Changed')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('The endpoint was saved.')).toBeVisible()

  // nothing can be typed that the answer would overwrite
  await page.route('**/api/endpoint?*', async (route) => {
    await new Promise((resolve) => setTimeout(resolve, 500))
    await route.continue()
  })
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('form > [inert]')).toBeVisible()
  await expect(page.locator('form > [inert]')).toHaveCount(0)
  await page.unroute('**/api/endpoint?*')

  // leaving with changes asks
  await page.getByLabel('Description *').fill('Lost')
  await page.getByRole('link', { name: 'Service group', exact: true }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Cancel' }).click()
  await expect(page.getByLabel('Description *')).toHaveValue('Lost')
  await page.getByRole('link', { name: 'Service group', exact: true }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Leave' }).click()
  await expect(page.getByRole('heading', { name: 'Service group', exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'busdox-docid-qns::' + invoice })).toBeVisible()

  await page.locator('.page-header').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByRole('dialog')).toContainText('1 endpoint')
  await page.getByRole('dialog').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByRole('heading', { name: 'Service groups' })).toBeVisible()
  await page.getByRole('searchbox').fill(value)
  await expect(page.getByText('Nothing was found.')).toBeVisible()
})

test('a redirect and a business card are created, changed and deleted', async ({ page }) => {
  await logIn(page)
  const id = await createServiceGroup(page, '9915:e2e-' + newId())
  await page.goto('./#/service-groups/edit?id=' + encodeURIComponent(id))
  await page.getByRole('link', { name: 'New redirect' }).click()
  await page.getByLabel('Document type ID *', { exact: true }).fill(invoice)
  await page.getByLabel('Target URL *').fill('https://smp.example.org/x')
  await page.getByLabel('Subject unique identifier *').fill('CN=Other')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'Redirect', exact: true })).toBeVisible()
  await page.getByLabel('Target URL *').fill('https://smp.example.org/y')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('The redirect was saved.')).toBeVisible()
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByText('There is no redirect to another SMP.')).toBeVisible()

  const name = 'Company ' + newId()
  await page.getByRole('link', { name: 'New business card' }).click()
  await page.getByLabel('Name *', { exact: true }).fill(name)
  await page.getByLabel('Country *').fill('at')
  await page.getByRole('button', { name: 'Add a contact' }).click()
  await page.getByLabel('E-mail').fill('nobody')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByLabel('E-mail')).toHaveAttribute('aria-invalid', 'true')
  await page.getByLabel('E-mail').fill('jane@example.org')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'Business card', exact: true })).toBeVisible()
  await expect(page.getByLabel('Country *')).toHaveValue('AT')
  await page.goto('./#/business-cards?search=' + encodeURIComponent(name))
  await expect(page.getByRole('link', { name: `${name} (AT)` })).toBeVisible()
  await page.getByRole('button', { name: 'Delete' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Delete' }).click()
  await expect(page.getByText('Nothing was found.')).toBeVisible()
  await api(page, 'DELETE', `/service-group?deleteInSml=false&id=${encodeURIComponent(id)}`)
})

test('an endpoint uses an Access Point and is copied', async ({ page }) => {
  await logIn(page)
  const id = await createServiceGroup(page, '9915:e2e-' + newId())
  const point = await api<{ id: string }>(page, 'POST', '/access-points', { name: 'ap-' + newId(), url: 'https://shared.example.org/as4', certificate: certificate() })
  await api(page, 'POST', '/endpoints', newEndpoint(id, { accessPointId: point.id, url: null, certificate: null, validTo: '2026-06-01' }))
  await page.goto('./#/service-groups/edit?id=' + encodeURIComponent(id))
  await expect(page.getByText('https://shared.example.org/as4')).toBeVisible()
  await page.locator('main .card').getByRole('link', { name: 'Copy' }).click()
  await expect(page.getByLabel('Access Point *')).toHaveValue(point.id)
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('alert')).toContainText('overlaps')
  await page.getByLabel('Valid from').fill('2026-06-02')
  await page.getByLabel('Valid to').fill('')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'Endpoint', exact: true })).toBeVisible()
  await api(page, 'DELETE', `/service-group?deleteInSml=false&id=${encodeURIComponent(id)}`)
  await api(page, 'DELETE', '/access-points/' + point.id)
})

test('no page is wider than a phone', async ({ page }) => {
  await logIn(page)
  const id = await createServiceGroup(page, '9915:e2e-with-a-very-long-participant-' + newId())
  const e = await api<{ id: string; documentType: { id: string }; process: { id: string } }>(page, 'POST', '/endpoints', newEndpoint(id, { url: 'https://ap.example.org/' + 'long'.repeat(30) }))
  await api(page, 'POST', '/business-cards', newBusinessCard(id, 'A company with quite a long name and more'))
  const redirectType = invoice.replace('Invoice##', 'Redirected##')
  await api(page, 'POST', '/redirects', {
    serviceGroupId: id, documentType: { scheme: 'busdox-docid-qns', value: redirectType }, targetUrl: 'https://smp.example.org/' + 'x'.repeat(120), subjectUniqueIdentifier: 'CN=x', certificate: null, extension: null,
  })
  const q = (values: Record<string, string>) => '?' + new URLSearchParams(values).toString()
  const pages = {
    '/': 'Overview',
    '/service-groups': 'Service groups',
    '/service-groups/new': 'New service group',
    ['/service-groups/edit' + q({ id })]: 'Service group',
    '/endpoints': 'Endpoints',
    '/endpoints/new': 'New endpoint',
    ['/endpoints/edit' + q({ serviceGroupId: id, documentTypeId: e.documentType.id, processId: e.process.id, endpointId: e.id })]: 'Endpoint',
    '/redirects': 'Redirects',
    '/redirects/new': 'New redirect',
    ['/redirects/edit' + q({ serviceGroupId: id, documentTypeId: 'busdox-docid-qns::' + redirectType })]: 'Redirect',
    '/business-cards': 'Business cards',
    '/business-cards/new': 'New business card',
    ['/business-cards/edit' + q({ serviceGroupId: id })]: 'Business card',
    '/account': 'My account',
  }
  const widths = (page.viewportSize()?.width ?? 0) < 600 ? [280, 430] : [700, 1280]
  for (const [path, title] of Object.entries(pages)) {
    await page.goto('./#' + path)
    await expect(page.getByRole('heading', { name: title, exact: true, level: 1 })).toBeVisible()
    await expect(page.locator('.loading')).toHaveCount(0)
    await expect(page.locator('main [role=alert]')).toHaveCount(0)
    for (const width of widths) {
      await page.setViewportSize({ width, height: 740 })
      const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
      expect(wide, `${title} at ${width}`).toBeLessThanOrEqual(0)
    }

    if (process.env.XENA_SMP_SHOTS) {
      await page.screenshot({ path: `${process.env.XENA_SMP_SHOTS}/${title.replaceAll(' ', '-')}-${widths[1]}.png`, fullPage: true })
    }
  }
  await api(page, 'DELETE', `/service-group?deleteInSml=false&id=${encodeURIComponent(id)}`)
})

test('records are copied', async ({ page }) => {
  await logIn(page)
  const value = '9915:e2e-' + newId()
  const id = await createServiceGroup(page, value)
  const redirect = { serviceGroupId: id, documentType: { scheme: 'busdox-docid-qns', value: invoice }, targetUrl: 'https://other.example.org/x', subjectUniqueIdentifier: 'CN=other', certificate: null, extension: null }
  await api(page, 'POST', '/redirects', redirect)
  await api(page, 'POST', '/business-cards', newBusinessCard(id, 'Copied'))

  await page.goto('./#/service-groups/edit?id=' + encodeURIComponent(id))
  await page.getByRole('link', { name: 'Copy', exact: true }).click()
  await expect(page.getByLabel('Participant ID *', { exact: true })).toHaveValue(value)
  await page.getByLabel('Participant ID *', { exact: true }).fill(value + '-2')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('.subtitle')).toHaveText(id + '-2')
  await expect(page.getByText('There is no redirect to another SMP.')).toBeVisible()

  await page.goto('./#/redirects/edit?' + new URLSearchParams({ serviceGroupId: id, documentTypeId: 'busdox-docid-qns::' + invoice }))
  await page.getByRole('link', { name: 'Copy', exact: true }).click()
  await expect(page.getByLabel('Target URL *')).toHaveValue(redirect.targetUrl)
  await page.getByLabel('Service group *').fill(id + '-2')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('.subtitle')).toHaveText(id + '-2')

  await page.goto('./#/business-cards/edit?serviceGroupId=' + encodeURIComponent(id))
  await page.getByRole('link', { name: 'Copy', exact: true }).click()
  await expect(page.getByLabel('Service group *')).toHaveValue('')
  await page.getByLabel('Service group *').fill(id + '-2')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('.subtitle')).toHaveText(id + '-2')
  expect((await api<{ entities: { names: { name: string }[] }[] }>(page, 'GET', '/business-card?serviceGroupId=' + encodeURIComponent(id + '-2'))).entities[0]!.names[0]!.name).toBe('Copied')

  // those of everybody are only looked at
  await page.goto('./#/transport-profiles/new?id=peppol-transport-as4-v2_0')
  await expect(page.getByLabel('ID *')).toHaveValue('peppol-transport-as4-v2_0')
  await page.goto('./#/smls')
  await page.locator('main table a').first().click()
  await page.getByRole('link', { name: 'Copy', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'New SML' })).toBeVisible()
  await expect(page.getByLabel('DNS zone *')).not.toHaveValue('')
  await api(page, 'DELETE', `/service-group?deleteInSml=false&id=${encodeURIComponent(id)}`)
  await api(page, 'DELETE', `/service-group?deleteInSml=false&id=${encodeURIComponent(id + '-2')}`)
})

test('the help is opened for all pages and stays so', async ({ page, browser }) => {
  const user = await createUser(browser)
  await logIn(page, user.name)
  await page.goto('./#/endpoints')
  const text = page.getByText('An endpoint tells senders where a participant receives', { exact: false })
  await expect(text).toBeHidden()
  const saved = page.waitForResponse('**/api/account/help')
  await page.getByText('Help', { exact: true }).click()
  await expect(text).toBeVisible()
  expect((await saved).status()).toBe(204)
  await page.goto('./#/redirects')
  await expect(page.getByText('A redirect sends everybody')).toBeVisible()
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
  await page.reload()
  await expect(page.getByText('A redirect sends everybody')).toBeVisible()
  await user.remove()
})
