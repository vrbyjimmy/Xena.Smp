import { createHmac, randomBytes } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { expect, test as base, type Browser, type Page } from '@playwright/test'

export const adminName = 'admin@example.org'
export const password = 'Secret-Pass1'
export const invoice = 'urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1'
export const billing = 'urn:fdc:peppol.eu:2017:poacc:billing:01:1.0'

/** Any valid certificate: that of the test server. */
export const certificate = () => readFileSync(new URL('../test-results/server/certificate.pem', import.meta.url), 'utf8')

export const newId = () => randomBytes(5).toString('hex')

/** Fails a test on errors in the console, those of the content security policy too; refused calls are no errors. */
export const test = base.extend<{ console: void }>({
  console: [
    async ({ page }, use) => {
      const errors: string[] = []
      page.on('pageerror', (e) => errors.push(e.message))
      page.on('console', (m) => {
        if (m.type() === 'error' && !m.text().startsWith('Failed to load resource')) {
          errors.push(m.text())
        }
      })
      await use()
      expect(errors).toEqual([])
    },
    { auto: true },
  ],
})

export { expect }

export async function logIn(page: Page, name = adminName, pass = password) {
  await page.goto('./')
  await fillLogin(page, name, pass)
  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()
}

export async function fillLogin(page: Page, name: string, pass: string) {
  await page.getByLabel('User name').fill(name)
  await page.getByLabel('Password').fill(pass)
  await page.getByRole('button', { name: 'Log in' }).click()
}

/** Calls the API with the login of the page. */
export async function api<T = Record<string, unknown>>(page: Page, method: string, path: string, body?: unknown): Promise<T> {
  const response = await page.request.fetch('../api' + path, { method, headers: { 'X-Xena-Smp': '1' }, ...(body === undefined ? {} : { data: body }) })
  const text = await response.text()
  expect(response.ok(), `${method} ${path}: ${text}`).toBe(true)
  return (text ? JSON.parse(text) : undefined) as T
}

export async function createServiceGroup(page: Page, value: string): Promise<string> {
  const session = await api<{ user: { id: string } }>(page, 'GET', '/session')
  const group = await api<{ participant: { id: string } }>(page, 'POST', '/service-groups', {
    participant: { scheme: 'iso6523-actorid-upis', value }, ownerId: session.user.id, extension: null, customProperties: [], createInSml: false,
  })
  return group.participant.id
}

export const newEndpoint = (serviceGroupId: string, changes: object = {}) => ({
  serviceGroupId, documentType: { scheme: 'busdox-docid-qns', value: invoice }, process: { scheme: 'cenbii-procid-ubl', value: billing }, transportProfile: 'peppol-transport-as4-v2_0',
  accessPointId: null, url: 'https://ap.example.org/as4', certificate: certificate(), validFrom: '2026-01-01', validTo: null, description: 'Test', technicalContact: 'help@example.org',
  technicalInformation: null, requireBusinessLevelSignature: false, minimumAuthenticationLevel: null, extension: null, ...changes,
})

export const newBusinessCard = (serviceGroupId: string, name: string) => ({
  serviceGroupId,
  entities: [{
    id: null, names: [{ name, languageCode: null }], countryCode: 'AT', geographicalInformation: 'Vienna', identifiers: [{ scheme: 'vat', value: 'ATU12345678' }], websiteUris: ['https://example.org'],
    contacts: [{ type: 'support', name: 'Jane', phoneNumber: null, email: 'jane@example.org' }], additionalInformation: null, registrationDate: '2020-01-31',
  }],
})

/** A user of the administration for one test: what it sets for itself and its password are no matter of the other tests. */
export async function createUser(browser: Browser): Promise<{ name: string; remove: () => Promise<void> }> {
  const admin = await browser.newPage({ ignoreHTTPSErrors: true })
  await logIn(admin)
  const name = `user-${newId()}@example.org`
  const user = await api<{ id: string }>(admin, 'POST', '/users', {
    userName: name, email: null, firstName: 'Test', lastName: 'User', description: null, locale: null, disabled: false, groupIds: ['ugconfig'], password,
  })
  return {
    name,
    remove: async () => {
      await api(admin, 'DELETE', '/users/' + user.id)
      await admin.close()
    },
  }
}

/** Waits when the time slot of the codes ends soon: a code must not get old on its way. */
export async function waitForTimeSlot(): Promise<void> {
  const left = 30_000 - (Date.now() % 30_000)
  if (left < 3_000) {
    await new Promise((resolve) => setTimeout(resolve, left))
  }
}

/** The code of an authenticator app (RFC 6238); every time slot has one that is taken once. */
export function totp(secret: string, slot = 0): string {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
  const bits = [...secret.replaceAll(/[\s=]/g, '')].map((c) => alphabet.indexOf(c).toString(2).padStart(5, '0')).join('')
  const key = Buffer.from(bits.match(/.{8}/g)!.map((b) => parseInt(b, 2)))
  const counter = Buffer.alloc(8)
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30_000) + slot))
  const hash = createHmac('sha1', key).update(counter).digest()
  return String((hash.readUInt32BE(hash[19]! & 15) & 0x7fffffff) % 1_000_000).padStart(6, '0')
}
