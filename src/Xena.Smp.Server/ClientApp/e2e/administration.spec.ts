import type { Page, Route } from '@playwright/test'
import { adminName, api, certificate, createServiceGroup, expect, fillLogin, logIn, newEndpoint, newId, password, test } from './helpers'

/** Opens a page by its address, as a bookmark does. */
const open = async (page: Page, path: string, heading: string) => {
  await page.goto('./#' + path)
  await expect(page.getByRole('heading', { name: heading, level: 1, exact: true })).toBeVisible()
}

const answer = (route: Route, json: unknown, status = 200) => route.fulfill({ status, json })
const confirm = (page: Page, name: string) => page.getByRole('dialog').getByRole('button', { name, exact: true }).click()

/** No page may be wider than the screen. */
const expectFits = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0)

// the test server must never call a real SML: what needs one is answered here
const mockSml = async (page: Page) =>
  page.route('**/api/form-options', async (route) => {
    const response = await route.fetch()
    await route.fulfill({ response, json: { ...(await response.json()), smlEnabled: true } })
  })

test('every page of the administration opens and fits the screen', async ({ page }) => {
  await logIn(page)
  await open(page, '/administration', 'Administration')
  await expect(page.locator('footer')).toContainText(/Our own SMP \d+\.\d+\.\d+ \(build \w+\)/)
  const links = page.locator('main .links a')
  await expect(links).toHaveCount(29)
  const titles = await links.locator('strong').allTextContents()
  for (const title of titles) {
    await links.filter({ has: page.locator('strong').getByText(title, { exact: true }) }).click()
    await expect(page.getByRole('heading', { name: title, level: 1, exact: true })).toBeVisible()
    await expect(page.getByText('Loading…')).toHaveCount(0)
    await expect(page.locator('.message.error')).toHaveCount(0)
    await expectFits(page)
    await page.goBack()
  }
})

test('an Access Point is created, used by endpoints and deleted', async ({ page }) => {
  await logIn(page)
  const name = 'ap-' + newId()
  const id = await createServiceGroup(page, '9915:e2e-' + newId())
  await api(page, 'POST', '/endpoints', newEndpoint(id, { url: `https://${name}.example.org/as4` }))
  await open(page, '/access-points', 'Access Points')
  await page.getByRole('link', { name: 'New Access Point' }).click()
  await page.getByLabel('Name *').fill('a b')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.locator('[aria-invalid=true]')).toHaveCount(3)
  await page.getByLabel('Name *').fill(name)
  await page.getByLabel('URL *').fill(`https://${name}.example.org/as4`)
  await page.getByLabel('Certificate *').fill(certificate())
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('0 endpoints')).toBeVisible()
  await page.getByRole('button', { name: 'Use in matching endpoints' }).click()
  await confirm(page, 'Use it')
  await expect(page.getByText('1 endpoint changed.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Delete' })).toHaveCount(0)
  await api(page, 'DELETE', `/service-group?id=${encodeURIComponent(id)}&deleteInSml=false`)
  await page.reload()
  await page.getByRole('button', { name: 'Delete' }).click()
  await confirm(page, 'Delete')
  await expect(page.getByRole('heading', { name: 'Access Points' })).toBeVisible()
  await page.getByRole('searchbox').fill(name)
  await expect(page.getByText('Nothing was found.')).toBeVisible()
})

test('a transport profile and an SML are created, changed and deleted', async ({ page }) => {
  await logIn(page)
  const name = 'e2e ' + newId()
  await open(page, '/transport-profiles/new', 'New transport profile')
  await page.getByLabel('ID *').fill('id/' + name)
  await page.getByLabel('Name *').fill(name)
  await page.getByRole('button', { name: 'Save' }).click()
  await page.getByRole('searchbox').fill(name)
  await page.getByRole('link', { name }).click()
  await page.getByLabel('Not to be used for new endpoints').check()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('The transport profile was saved.')).toBeVisible()
  await open(page, '/transport-profiles?search=' + encodeURIComponent(name), 'Transport profiles')
  await expect(page.getByText('deprecated')).toBeVisible()
  await page.getByRole('button', { name: 'Delete' }).click()
  await confirm(page, 'Delete')
  await expect(page.getByText('Nothing was found.')).toBeVisible()
  await open(page, '/transport-profiles?search=peppol-transport-as4-v2_0', 'Transport profiles')
  await expect(page.getByRole('button', { name: 'Delete' })).toHaveCount(0)

  await open(page, '/smls/new', 'New SML')
  await page.getByLabel('Name *').fill(name)
  await page.getByLabel('DNS zone *').fill('sml.example.org.')
  await page.getByLabel('URL *').fill('sml')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByLabel('URL *')).toHaveAttribute('aria-invalid', 'true')
  await page.getByLabel('URL *').fill('https://sml.example.org/edelivery-sml')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'SML', exact: true })).toBeVisible()
  await open(page, '/smls?search=' + encodeURIComponent(name), 'SMLs')
  await page.getByRole('button', { name: 'Delete' }).click()
  await confirm(page, 'Delete')
  await expect(page.getByText('Nothing was found.')).toBeVisible()
})

test('a user gets a group, a password and an API token, and sees less than an administrator', async ({ page, browser }) => {
  await logIn(page)
  const name = `e2e-${newId()}@example.org`
  await open(page, '/user-groups/new', 'New user group')
  const group = 'Group ' + newId()
  await page.getByLabel('Name *').fill(group)
  await page.getByLabel('Config user').check()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'User group', exact: true })).toBeVisible()

  await open(page, '/users/new', 'New user')
  await page.getByLabel('User name *').fill(name)
  await page.getByLabel('Password *').fill('x')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByLabel('Password *')).toHaveAttribute('aria-invalid', 'true')
  await page.getByLabel('Password *').fill(password)
  await page.getByLabel(group).check()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByRole('heading', { name: 'User', exact: true })).toBeVisible()
  await expect(page.locator('.subtitle')).toHaveText(name)

  await page.getByLabel('New password').fill('Other-Pass2')
  await page.getByRole('button', { name: 'Set the password' }).click()
  await confirm(page, 'Set it')
  await expect(page.getByText('The password was set.')).toBeVisible()

  await page.getByLabel('What it is for').or(page.getByLabel('Description').last()).last().fill('e2e token')
  await page.getByLabel('Your password').fill(password)
  await page.getByRole('button', { name: 'Create the token' }).click()
  await expect(page.locator('.secret')).not.toBeEmpty()
  await page.getByRole('button', { name: 'I have kept it' }).click()
  const token = page.getByRole('row', { name: 'e2e token' })
  await expect(token).toContainText('valid')
  await token.getByRole('button', { name: 'Revoke' }).click()
  await confirm(page, 'Revoke')
  await expect(token).toContainText('revoked')
  await expectFits(page)

  const context = await browser.newContext({ ignoreHTTPSErrors: true, viewport: page.viewportSize() })
  const other = await context.newPage()
  await other.goto(new URL('./', page.url().split('#')[0]).href)
  await fillLogin(other, name, 'Other-Pass2')
  await expect(other.getByRole('heading', { name: 'Overview' })).toBeVisible()
  await other.goto(page.url().split('#')[0] + '#/administration')
  await expect(other.locator('main .links a strong')).toHaveText(['Participant migrations', 'Export and import', 'Transport profiles', 'Names of identifiers', 'SMLs', 'Settings', 'REST API', 'Countries, currencies, languages and time zones'])
  await other.goto(page.url().split('#')[0] + '#/smls/edit?id=peppolprod')
  await expect(other.getByLabel('Name *')).toBeDisabled()
  await expect(other.getByRole('button', { name: 'Save' })).toHaveCount(0)
  await context.close()

  await page.locator('.page-header').getByRole('button', { name: 'Delete' }).click()
  await confirm(page, 'Delete')
  await page.getByRole('searchbox').fill(name)
  await expect(page.getByText('Nothing was found.')).toBeVisible()
})

test('the settings tell what is wrong at the field', async ({ page }) => {
  await logIn(page)
  await open(page, '/settings', 'Settings')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('The settings were saved.')).toBeVisible()
  await page.getByLabel('Publish business cards in the Peppol Directory').check()
  await page.getByLabel('URL *').fill('directory')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByLabel('URL *')).toHaveAttribute('aria-invalid', 'true')
  await expect(page.getByLabel('URL *')).toBeFocused()
})

test('service groups are exported and imported', async ({ page }) => {
  await logIn(page)
  const id = await createServiceGroup(page, '9915:e2e-' + newId())
  await open(page, '/service-groups/edit?id=' + encodeURIComponent(id), 'Service group')
  const waiting = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Export' }).click()
  const file = await waiting
  expect(file.suggestedFilename()).toMatch(/^smp-data-.*\.xml$/)
  await api(page, 'DELETE', `/service-group?id=${encodeURIComponent(id)}&deleteInSml=false`)

  await open(page, '/exchange', 'Export and import')
  await page.getByLabel('File *').setInputFiles({ name: 'export.xml', mimeType: 'application/xml', buffer: (await import('node:fs')).readFileSync(await file.path()) })
  // the server runs one import at a time, and the same test runs in the other project
  await expect(async () => {
    await page.getByRole('button', { name: 'Only check the file' }).click({ timeout: 2000 })
    await expect(page.getByRole('heading', { name: 'Result of the check' })).toBeVisible({ timeout: 3000 })
  }).toPass()
  await expect(async () => {
    await page.getByRole('button', { name: 'Import', exact: true }).click({ timeout: 2000 })
    await confirm(page, 'Import')
    await expect(page.getByRole('heading', { name: 'Result of the import' })).toBeVisible({ timeout: 3000 })
  }).toPass()
  await expect(page.getByText(id).first()).toBeVisible()
  await expectFits(page)
  await api(page, 'DELETE', `/service-group?id=${encodeURIComponent(id)}&deleteInSml=false`)
})

test('all service groups are exported in the background', async ({ page }) => {
  await logIn(page)
  await open(page, '/exchange', 'Export and import')
  await page.getByRole('combobox', { name: 'Service groups' }).selectOption('all')
  // one at a time, and the same test runs in the other project
  await expect(async () => {
    await page.getByRole('button', { name: 'Create the file' }).click({ timeout: 2000 })
    await expect(page.getByText('The export has ended.')).toBeVisible({ timeout: 3000 })
  }).toPass()
  await page.getByRole('link', { name: 'Open the files' }).click()
  const waiting = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download' }).first().click()
  expect((await waiting).suggestedFilename()).toMatch(/^smp-data-.*\.xml$/)
  await expectFits(page)
})

test('a failed export is no success', async ({ page }) => {
  await logIn(page)
  await page.route('**/api/exports', (route) => route.fulfill({ status: 202, json: { jobId: 'x' } }))
  await page.route('**/api/jobs/x', (route) => route.fulfill({ json: { id: 'x', success: false, result: 'The disk is full' } }))
  await open(page, '/exchange', 'Export and import')
  await page.getByRole('combobox', { name: 'Service groups' }).selectOption('all')
  await page.getByRole('button', { name: 'Create the file' }).click()
  await expect(page.getByText('The export has failed: The disk is full')).toBeVisible()
})

test('values are replaced everywhere by bulk changes', async ({ page }) => {
  await logIn(page)
  const key = newId()
  const id = await createServiceGroup(page, '9915:e2e-' + key)
  await api(page, 'POST', '/endpoints', newEndpoint(id, { url: `https://${key}.example.org/old`, technicalContact: key + '@example.org' }))
  const change = async (kind: string, value: string, fill: () => Promise<void>) => {
    await open(page, `/bulk-changes?kind=${kind}&search=${encodeURIComponent(value)}`, 'Bulk changes')
    await expectFits(page)
    await page.getByRole('link', { name: value }).click()
    await expect(page.getByText('Used by')).toBeVisible()
    await fill()
    await expectFits(page)
    // one at a time, and the same test runs in the other project
    await expect(async () => {
      await page.getByRole('button', { name: 'Change', exact: true }).click({ timeout: 2000 })
      await confirm(page, 'Change')
      await expect(page.getByRole('heading', { name: 'Bulk changes', level: 1 })).toBeVisible({ timeout: 2000 })
    }).toPass()
  }
  await change('url', `https://${key}.example.org/old`, () => page.getByLabel('New URL *').fill(`https://${key}.example.org/new`))
  await change('technicalcontacturl', key + '@example.org', () => page.getByLabel('New technical contact *').fill(key + '@example.com'))
  await expect(async () => {
    const group = JSON.stringify(await api(page, 'GET', '/service-group?id=' + encodeURIComponent(id)))
    expect(group).toContain(key + '.example.org/new')
  }).toPass()
  await open(page, '/jobs?type=bulk-change-url', 'Jobs')
  await expect(page.getByRole('link', { name: 'Bulk change of the endpoint URL' }).first()).toBeVisible()
  // only of this service group, as the other tests have endpoints of the same document type
  await change('servicevalidity', 'Invoice-2::Invoice', async () => {
    await page.getByLabel('Service group', { exact: true }).selectOption(id)
    await page.getByLabel('Valid to', { exact: true }).selectOption('set')
    await page.getByLabel('New end').fill('2035-03-31')
    await expect(page.getByText('They end at the start of this day.')).toBeVisible()
  })
  await expect(async () => {
    expect(JSON.stringify(await api(page, 'GET', '/service-group?id=' + encodeURIComponent(id)))).toContain('2035-03-3')
  }).toPass()
  await open(page, '/bulk-changes?kind=servicevalidity', 'Bulk changes')
  await page.locator('tbody a').first().click()
  await page.getByLabel('Valid to', { exact: true }).selectOption('set')
  await page.getByRole('button', { name: 'Change', exact: true }).click()
  await expect(page.getByText('The date is missing.')).toBeVisible()
  await page.getByLabel('Valid to', { exact: true }).selectOption('keep')
  await open(page, '/bulk-changes?kind=owner', 'Bulk changes')
  await page.locator('tbody a').first().click()
  await page.getByLabel('Search by participant ID').fill(key)
  await expect(page.getByText(id)).toBeVisible()
  await expectFits(page)
  await api(page, 'DELETE', `/service-group?id=${encodeURIComponent(id)}&deleteInSml=false`)
})

test('problems are found and lead to the endpoint', async ({ page }) => {
  await logIn(page)
  const key = newId()
  const id = await createServiceGroup(page, '9915:e2e-' + key)
  await api(page, 'POST', '/endpoints', newEndpoint(id, { url: `https://${key}.example.org/as4`, validFrom: '2020-01-01', validTo: '2021-01-01' }))
  await open(page, '/problems', 'Tasks and problems')
  await page.getByRole('searchbox').fill(key)
  await expect(page.getByText('1 found', { exact: true })).toBeVisible()
  await expect(page.getByText('An endpoint is not valid any more')).toBeVisible()
  await expectFits(page)
  await page.getByRole('combobox', { name: 'Show' }).selectOption('info')
  await expect(page.getByText('Nothing was found.')).toBeVisible()
  await page.getByRole('combobox', { name: 'Show' }).selectOption('error')
  await page.getByRole('link', { name: id }).click()
  await expect(page.getByRole('heading', { name: 'Endpoint', level: 1 })).toBeVisible()
  await open(page, '/service-groups/edit?id=' + encodeURIComponent(id), 'Service group')
  await expect(page.locator('.identifier-name').first()).toContainText('Peppol')
  await expectFits(page)
  await api(page, 'DELETE', `/service-group?id=${encodeURIComponent(id)}&deleteInSml=false`)
})

test('the audit trail shows what was done and is filtered', async ({ page }) => {
  await logIn(page)
  const id = await createServiceGroup(page, '9915:e2e-' + newId())
  await open(page, '/audit', 'Audit trail')
  await page.getByRole('searchbox').fill(id)
  await expect(page.getByRole('row').filter({ hasText: id }).filter({ hasText: adminName })).toHaveCount(1)
  await page.getByRole('combobox', { name: 'Action' }).selectOption('delete')
  await expect(page.getByText('Nothing was found.')).toBeVisible()
  await page.reload()
  await expect(page.getByRole('combobox', { name: 'Action' })).toHaveValue('delete')
})

test('the SMP is registered in the SML, and its differences are repaired', async ({ page }) => {
  await mockSml(page)
  const registration = { state: 'notRegistered', checkedAt: '2027-01-01T10:00:00Z', logicalAddress: null as string | null, physicalAddress: null, error: null }
  const status = { smlEnabled: true, smlId: 'test', smlName: 'Test SML', smpId: 'TEST-SMP', defaultLogicalAddress: 'https://smp.example.org', registration }
  await page.route('**/api/sml/registration', (route) => {
    const method = route.request().method()
    if (method !== 'GET') {
      Object.assign(registration, method === 'DELETE' ? { state: 'notRegistered', logicalAddress: null } : { state: 'registered', logicalAddress: route.request().postDataJSON().logicalAddress })
    }

    return answer(route, status)
  })
  await page.route('**/api/sml/participant-count', (route) => answer(route, { count: 7, hasMore: false }))
  await logIn(page)
  await open(page, '/sml-registration', 'SML registration')
  await expect(page.getByLabel('Address *')).toHaveValue('https://smp.example.org')
  await page.getByRole('button', { name: 'Register' }).click()
  await expect(page.getByText('This SMP was registered in the SML.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Change the address' })).toBeVisible()
  await page.getByRole('button', { name: 'Remove from the SML' }).click()
  await expect(page.getByRole('dialog')).toContainText('7 participants')
  await confirm(page, 'Remove it')
  await expect(page.getByRole('button', { name: 'Register' })).toBeVisible()

  const job = { id: 'c1', jobType: 'sml-sync', description: 'Compare', start: '2027-01-01T10:00:00Z', end: '2027-01-01T10:01:05Z', success: true, userId: 'x', userName: 'admin', resultType: null, result: null }
  const jobs: object[] = []
  let asked = 0
  const repairs: unknown[] = []
  await page.route('**/api/jobs/running', (route) => answer(route, { sml: asked++ % 2 === 1, directoryPush: false, import: false, export: false, bulkChange: false }))
  await page.route(/\/api\/sml\/comparisons(\?|$)/, (route) => {
    if (route.request().method() === 'POST') {
      jobs.push(job)
      return answer(route, { jobId: 'c1' }, 202)
    }

    return answer(route, { items: jobs, totalCount: jobs.length })
  })
  await page.route('**/api/sml/comparisons/c1', (route) =>
    answer(route, { job, failure: null, summary: { smlId: 'test', smpId: 'TEST-SMP', smlParticipantCount: 31, localParticipantCount: 2, missingInSmlCount: 1, orphansInSmlCount: 30, areAllLocalParticipantsMissing: false } }))
  await page.route('**/api/sml/comparisons/c1/participants?*', (route) => {
    const query = new URL(route.request().url()).searchParams
    const all = query.get('action') === 'registerMissing' ? ['iso6523-actorid-upis::9915:missing'] : Array.from({ length: 30 }, (_, i) => `iso6523-actorid-upis::9915:orphan${i}`)
    const skip = Number(query.get('skip'))
    return answer(route, { items: all.slice(skip, skip + 25), totalCount: all.length })
  })
  await page.route('**/api/sml/comparisons/c1/repair', (route) => {
    repairs.push(route.request().postDataJSON())
    return answer(route, { jobId: 'r1' }, 202)
  })
  await open(page, '/sml-comparisons', 'SML comparison')
  await page.getByRole('button', { name: 'Compare now' }).click()
  await page.getByRole('link', { name: 'Compare', exact: true }).click()
  await expect(page.getByText('1 min 5 s')).toBeVisible()
  const orphans = page.getByRole('region', { name: 'Only in the SML: 30' })
  await expect(orphans.getByRole('button', { name: 'Remove from the SML' })).toBeDisabled()
  await orphans.getByLabel('9915:orphan3', { exact: false }).first().check()
  await orphans.getByRole('button', { name: 'Next' }).click()
  await orphans.getByLabel('9915:orphan29').check()
  await expect(orphans.getByText('2 selected')).toBeVisible()
  await expectFits(page)
  await orphans.getByRole('button', { name: 'Remove from the SML' }).click()
  await confirm(page, 'Remove from the SML')
  await expect(page.getByRole('heading', { name: 'SML comparison' })).toBeVisible()
  expect(repairs).toEqual([{ action: 'removeOrphans', participants: ['iso6523-actorid-upis::9915:orphan3', 'iso6523-actorid-upis::9915:orphan29'] }])
})

test('a participant is given away, and the DNS is asked', async ({ page }) => {
  await mockSml(page)
  await logIn(page)
  const id = await createServiceGroup(page, '9915:e2e-' + newId())
  const migration = { id: 'm1', direction: 'outbound', state: 'inProgress', participantId: id, initiationDateTime: '2027-01-01T10:00:00Z', migrationKey: 'Key-1' }
  const calls: string[] = []
  await page.route('**/api/migrations**', (route) => answer(route, { items: [migration], totalCount: 1 }))
  await page.route('**/api/migrations/**', (route) => {
    calls.push(route.request().url().split('/api')[1]!)
    migration.migrationKey = 'Key-2'
    return calls.length === 1 ? answer(route, migration, 201) : route.fulfill({ status: 204 })
  })
  await page.route('**/api/dns-check', (route) => answer(route, [{ serviceGroupId: id, state: 'resolved', dnsName: 'x', smpUrl: 'https://other.example.org', error: null }]))
  await open(page, '/migrations', 'Participant migrations')
  await page.getByRole('link', { name: 'Give a participant away' }).click()
  await page.getByLabel('Service group *').fill(id)
  await page.getByRole('button', { name: 'Start' }).click()
  await expect(page.getByText('Key-2')).toBeVisible()
  await page.getByRole('button', { name: 'Check the DNS' }).click()
  await expect(page.getByText('The DNS names the SMP https://other.example.org')).toBeVisible()
  await expectFits(page)
  await page.getByRole('button', { name: 'Finish' }).click()
  await confirm(page, 'Delete it here')
  await expect(page.getByText('The migration is finished.')).toBeVisible()
  expect(calls).toEqual(['/migrations/outbound', '/migrations/m1/finalize'])

  await open(page, '/service-groups/edit?id=' + encodeURIComponent(id), 'Service group')
  await page.getByRole('button', { name: 'Check the DNS' }).click()
  await expect(page.getByText('The DNS names the SMP https://other.example.org')).toBeVisible()

  // what the DNS knows can be removed from the SML, and the other way round
  const changes: string[] = []
  await page.route('**/api/service-group/sml?**', (route) => {
    changes.push(route.request().method())
    return route.fulfill({ status: 204 })
  })
  await page.getByRole('button', { name: 'Remove from the SML' }).click()
  await confirm(page, 'Remove')
  await expect(page.getByText('The participant was removed from the SML.')).toBeVisible()
  await page.unroute('**/api/dns-check')
  await page.route('**/api/dns-check', (route) => answer(route, [{ serviceGroupId: id, state: 'notRegistered', dnsName: 'x', smpUrl: null, error: null }]))
  await page.getByRole('button', { name: 'Check the DNS' }).click()
  await page.getByRole('button', { name: 'Register in the SML' }).click()
  await confirm(page, 'Register')
  await expect(page.getByText('The participant was registered in the SML.')).toBeVisible()
  await expectFits(page)
  expect(changes).toEqual(['DELETE', 'POST'])
})

test('the state of a migration is no hidden filter of the other direction', async ({ page }) => {
  await logIn(page)
  await open(page, '/migrations?state=cancelled', 'Participant migrations')
  await expect(page.getByText('Nothing was found.')).toBeVisible()
  await page.getByRole('combobox', { name: 'Participants' }).selectOption('inbound')
  await expect(page.getByText('No participant was taken over yet.')).toBeVisible()
  expect(page.url()).not.toContain('state=')
})

test('a page opened after the end of the login is complete once there is a new one', async ({ page }) => {
  await logIn(page)
  await page.context().clearCookies()
  await page.goto('./#/exchange')
  await expect(page.getByRole('button', { name: 'Log in' })).toBeVisible()
  await fillLogin(page, adminName, password)
  await expect(page.getByLabel('Owner')).toContainText(adminName)
})

test('the import tells what happens in the SML', async ({ page }) => {
  await mockSml(page)
  await logIn(page)
  await open(page, '/exchange', 'Export and import')
  await page.getByLabel('File *').setInputFiles({ name: 'export.xml', mimeType: 'application/xml', buffer: Buffer.from('<x/>') })
  await page.getByRole('button', { name: 'Import', exact: true }).click()
  await expect(page.getByRole('dialog')).toContainText('Every new service group is registered in the SML.')
})

test('long names do not make a page wider than a small phone', async ({ page }) => {
  const name = 'a-very-long-user-name'.repeat(5) + '@example.org'
  await page.route('**/api/owners?*', (route) => answer(route, { items: [{ id: 'x', userName: name }], totalCount: 1 }))
  await page.route('**/api/users?*', (route) =>
    answer(route, { items: [{ id: 'x', userName: name, email: null, firstName: name, lastName: null, description: null, disabled: false, groupIds: [], twoFactor: null, lockedOutUntil: null, lastLoginDateTime: null, loginCount: 0 }], totalCount: 1 }))
  await logIn(page)
  await page.setViewportSize({ width: 280, height: 650 })
  for (const [path, heading] of [['/audit', 'Audit trail'], ['/users', 'Users'], ['/exchange', 'Export and import'], ['/migrations', 'Participant migrations'], ['/jobs', 'Jobs'], ['/settings', 'Settings'], ['/sml-registration', 'SML registration']] as const) {
    await open(page, path, heading)
    await expect(page.getByText('Loading…')).toHaveCount(0)
    await page.waitForLoadState('networkidle')
    await expectFits(page)
  }
})
