// The calls of the JSON API of the administration (src/Xena.Smp.Server/Administration), and their types.

export interface ApiErrorItem {
  code: string
  message: string
  field?: string
}

/** A refused or failed call. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    readonly errors: readonly ApiErrorItem[],
  ) {
    super(errors.map((e) => e.message).join('\n'))
  }

  has(code: string): boolean {
    return this.errors.some((e) => e.code === code)
  }
}

export type Query = Record<string, string | number | boolean | null | undefined>

// the page is at …/admin/: relative, as a reverse proxy may serve the site below a path
const base = '../api'

const listeners = new Set<() => void>()

/** Calls the listener when the server says that nobody is logged in (any more). */
export function onNotLoggedIn(listener: () => void): void {
  listeners.add(listener)
}

export function buildUrl(path: string, query: Query = {}): string {
  const parameters = new URLSearchParams()
  for (const [name, value] of Object.entries(query)) {
    if (value !== null && value !== undefined && value !== '') {
      parameters.set(name, String(value))
    }
  }

  return base + path + (parameters.size > 0 ? '?' + parameters.toString() : '')
}

export async function call<T = void>(method: 'GET' | 'POST' | 'PUT' | 'DELETE', path: string, query?: Query, body?: unknown, signal?: AbortSignal): Promise<T> {
  let response: Response
  try {
    response = await fetch(buildUrl(path, query), {
      method,
      credentials: 'same-origin',
      headers: { 'X-Xena-Smp': '1', ...(body === undefined ? {} : { 'Content-Type': 'application/json' }) },
      body: body === undefined ? null : JSON.stringify(body),
      signal: signal ?? null,
    })
  } catch (e) {
    if (signal?.aborted) {
      throw e
    }

    throw new ApiError(0, [{ code: 'Unreachable', message: 'The server can not be reached. Try again later.' }])
  }

  const text = await response.text()
  let json: unknown
  try {
    json = text === '' ? undefined : JSON.parse(text)
  } catch {
    json = undefined
  }

  if (!response.ok) {
    const errors = (json as { errors?: ApiErrorItem[] } | undefined)?.errors
    const error = new ApiError(response.status, errors?.length ? errors : [{ code: 'Failed', message: `The server failed (HTTP ${response.status}). Its log tells why.` }])
    if (response.status === 401 && error.has('NotLoggedIn')) {
      listeners.forEach((l) => l())
    }

    throw error
  }

  return json as T
}

export const get = <T>(path: string, query?: Query, signal?: AbortSignal) => call<T>('GET', path, query, undefined, signal)

/** All rows of a paged list. */
export async function getAll<T>(path: string, query: Query = {}): Promise<T[]> {
  const items: T[] = []
  for (;;) {
    const page = await get<Page<T>>(path, { ...query, skip: items.length, take: 500 })
    items.push(...page.items)
    if (page.items.length === 0 || items.length >= page.totalCount) {
      return items
    }
  }
}

export interface Page<T> {
  items: T[]
  totalCount: number
}

export interface SessionUser {
  id: string
  userName: string
  email: string | null
  firstName: string | null
  lastName: string | null
  isAdministrator: boolean
  twoFactorEnabled: boolean
  recoveryCodeCount: number
}

export interface SessionResponse {
  twoFactorRequired: boolean
  user: SessionUser | null
}

export interface SystemMessage {
  type: 'info' | 'warning' | 'error' | 'success'
  message: string | null
}

export interface SchemeOptions {
  default: string | null
  isMandatory: boolean
}

export interface FormOptions {
  identifierType: string
  restType: string
  participant: SchemeOptions
  documentType: SchemeOptions
  process: SchemeOptions
  smlEnabled: boolean
  directoryEnabled: boolean
  directoryAutoUpdate: boolean
  predefinedCustomProperties: { name: string; displayName: string; valueRule: string }[]
}

export interface Overview {
  serviceGroups: number
  documentTypes: number
  endpoints: number
  redirects: number
  businessCards: number
  accessPoints: number
}

export interface Identifier {
  id: string
  scheme: string
  value: string
}

export interface IdentifierInput {
  scheme: string | null
  value: string
}

export interface Owner {
  id: string
  userName: string
}

export interface Certificate {
  isValid: boolean
  subject: string | null
  issuer: string | null
  serialNumber: string | null
  notBefore: string | null
  notAfter: string | null
}

export interface CustomProperty {
  type: 'public' | 'private'
  name: string
  value: string
}

export interface ServiceGroupSummary {
  participant: Identifier
  ownerId: string
  ownerName: string | null
  businessCardName: string | null
  hasExtension: boolean
  customPropertyCount: number
  documentTypeCount: number
  processCount: number
  endpointCount: number
}

export interface ServiceGroup {
  version: string
  participant: Identifier
  ownerId: string
  ownerName: string | null
  lastModified: string | null
  extension: string | null
  customProperties: CustomProperty[]
  hasBusinessCard: boolean
  serviceInformation: ServiceInformation[]
  redirects: RedirectSummary[]
}

export interface EndpointSummary {
  id: string
  transportProfile: string
  url: string | null
  accessPointId: string | null
  accessPointName: string | null
  validFrom: string | null
  validTo: string | null
  certificateNotAfter: string | null
}

export interface ServiceInformation {
  serviceGroupId: string
  documentType: Identifier
  processes: { process: Identifier; endpoints: EndpointSummary[] }[]
}

/** What is entered for an endpoint. */
export interface EndpointValues {
  accessPointId: string | null
  url: string | null
  certificate: string | null
  validFrom: string | null
  validTo: string | null
  description: string | null
  technicalContact: string | null
  technicalInformation: string | null
  requireBusinessLevelSignature: boolean
  minimumAuthenticationLevel: string | null
  extension: string | null
}

export interface Endpoint extends EndpointValues {
  version: string
  id: string
  serviceGroupId: string
  documentType: Identifier
  process: Identifier
  transportProfile: string
  accessPoint: AccessPoint | null
  certificateInfo: Certificate | null
}

export interface AccessPoint {
  id: string
  version: string
  name: string
  url: string | null
  certificate: string | null
  certificateInfo: Certificate | null
}

export interface TransportProfile {
  id: string
  name: string
  isDeprecated: boolean
}

export interface RedirectSummary {
  serviceGroupId: string
  documentType: Identifier
  targetUrl: string
}

export interface RedirectValues {
  targetUrl: string | null
  subjectUniqueIdentifier: string | null
  certificate: string | null
  extension: string | null
}

export interface Redirect extends RedirectValues {
  version: string
  serviceGroupId: string
  documentType: Identifier
  certificateInfo: Certificate | null
}

export interface BusinessCardSummary {
  serviceGroupId: string
  entities: { name: string; countryCode: string; identifierCount: number; contactCount: number }[]
}

export interface BusinessEntity {
  id: string | null
  names: { name: string; languageCode: string | null }[]
  countryCode: string
  geographicalInformation: string | null
  identifiers: { scheme: string; value: string }[]
  websiteUris: string[]
  contacts: { type: string | null; name: string | null; phoneNumber: string | null; email: string | null }[]
  additionalInformation: string | null
  registrationDate: string | null
}

export interface BusinessCard {
  version: string
  serviceGroupId: string
  entities: BusinessEntity[]
}

export interface TwoFactorInfo {
  twoFactor: { enabled: boolean; recoveryCodeCount: number } | null
}

/** The rows of the paged lists. */
export interface ListRows {
  '/service-groups': ServiceGroupSummary
  '/endpoints': ServiceInformation
  '/redirects': RedirectSummary
  '/business-cards': BusinessCardSummary
}
