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
  // a file is sent as it is
  const isFile = body instanceof Blob
  const response = await send(path, query, {
    method,
    headers: body === undefined ? {} : { 'Content-Type': isFile ? 'application/xml' : 'application/json' },
    body: body === undefined ? null : isFile ? body : JSON.stringify(body),
    signal: signal ?? null,
  })
  const text = await response.text()
  return parse(text) as T
}

/** Gets a file and lets the browser save it. */
export async function download(path: string, query?: Query): Promise<void> {
  const response = await send(path, query, { method: 'GET' })
  const name = /filename="?([^";]+)/.exec(response.headers.get('Content-Disposition') ?? '')?.[1] ?? 'download'
  const url = URL.createObjectURL(await response.blob())
  const link = document.createElement('a')
  link.href = url
  link.download = name
  link.click()
  setTimeout(() => URL.revokeObjectURL(url), 60_000)
}

function parse(text: string): unknown {
  try {
    return text === '' ? undefined : JSON.parse(text)
  } catch {
    return undefined
  }
}

/** Sends a call; throws when it was refused. */
async function send(path: string, query: Query | undefined, init: RequestInit & { headers?: Record<string, string> }): Promise<Response> {
  const signal = init.signal
  let response: Response
  try {
    response = await fetch(buildUrl(path, query), { ...init, credentials: 'same-origin', headers: { 'X-Xena-Smp': '1', ...init.headers } })
  } catch (e) {
    if (signal?.aborted) {
      throw e
    }

    throw new ApiError(0, [{ code: 'Unreachable', message: 'The server can not be reached. Try again later.' }])
  }

  if (!response.ok) {
    const errors = (parse(await response.text()) as { errors?: ApiErrorItem[] } | undefined)?.errors
    const error = new ApiError(response.status, errors?.length ? errors : [{ code: 'Failed', message: `The server failed (HTTP ${response.status}). Its log tells why.` }])
    if (response.status === 401 && error.has('NotLoggedIn')) {
      listeners.forEach((l) => l())
    }

    throw error
  }

  return response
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
  helpExpanded: boolean
}

export interface SessionResponse {
  twoFactorRequired: boolean
  user: SessionUser | null
}

export interface Application {
  name: string
  version: string
  build: string | null
  isTest: boolean
  logo: string | null
  imprintText: string | null
  imprintUrl: string | null
  imprintInNewTab: boolean
  directoryName: string
  twoFactorEnabled: boolean
  showExtensions: boolean
  systemMessageMarkdown: boolean
  isHrEDelivery: boolean
  showSessions: boolean
  networkTools: boolean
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
  smlMissing: boolean
  directoryMissing: boolean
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
  /** Only when the list should show it. */
  extension: string | null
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
  startsAt: string | null
  endsAt: string | null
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
  isPredefined: boolean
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

export interface Sml {
  id: string
  version: string
  displayName: string
  dnsZone: string
  managementServiceUrl: string
  urlSuffixManageSmp: string
  urlSuffixManageParticipant: string
  clientCertificateRequired: boolean
  isDeprecated: boolean
  isSelected: boolean
}

export interface SmlRegistration {
  smlEnabled: boolean
  smlId: string | null
  smlName: string | null
  smpId: string | null
  defaultLogicalAddress: string | null
  registration: {
    state: 'registered' | 'notRegistered' | 'checkFailed'
    checkedAt: string
    logicalAddress: string | null
    physicalAddress: string | null
    error: string | null
  } | null
}

export interface Job {
  id: string
  jobType: string
  description: string
  start: string
  end: string
  success: boolean
  userId: string
  userName: string | null
  resultType: 'text' | 'xml' | null
  result: string | null
}

export interface RunningJobs {
  sml: boolean
  directoryPush: boolean
  import: boolean
  export: boolean
  bulkChange: boolean
}

export interface StartedJob {
  jobId: string
}

export type BulkChangeKind = 'url' | 'technicalcontacturl' | 'servicevalidity' | 'certificate' | 'owner'

/** A value that a bulk change can replace. */
export interface BulkChangeValue {
  key: string
  name: string
  certificate: Certificate | null
  serviceGroupCount: number
  endpointCount: number | null
}

export interface BulkChangeDetail {
  value: BulkChangeValue
  text: string
  serviceGroupIds: string[]
}

export interface SmlComparison {
  job: Job
  summary: { smlId: string; smpId: string; smlParticipantCount: number; localParticipantCount: number; missingInSmlCount: number; orphansInSmlCount: number; areAllLocalParticipantsMissing: boolean } | null
  failure: string | null
}

export type SmlRepairAction = 'registerMissing' | 'removeOrphans' | 'createLocally'

export interface Migration {
  id: string
  direction: 'outbound' | 'inbound'
  state: 'inProgress' | 'cancelled' | 'migrated'
  participantId: string
  initiationDateTime: string
  migrationKey: string
}

export interface InboundMigrationResult {
  serviceGroupCreated: boolean
  migrationCreated: boolean
  outboundMigrationFinalized: boolean | null
  success: boolean
}

export interface DnsCheck {
  serviceGroupId: string
  state: 'resolved' | 'notRegistered' | 'lookupFailed'
  dnsName: string
  smpUrl: string | null
  error: string | null
}

export type ImportLevel = 'info' | 'warning' | 'error'

export interface ImportReport {
  settings: { dryRun: boolean }
  actions: { datetime: string; level: ImportLevel; participantID: string | null; message: string }[]
}

export interface Settings {
  version: string
  restWritableApiDisabled: boolean
  directoryIntegrationRequired: boolean
  directoryIntegrationEnabled: boolean
  directoryIntegrationAutoUpdate: boolean
  directoryHostName: string | null
  smlRequired: boolean
  smlEnabled: boolean
  smlInfoId: string | null
  extendedHelpEnabled: boolean
}

export interface User {
  id: string
  version: string
  userName: string
  email: string | null
  firstName: string | null
  lastName: string | null
  description: string | null
  locale: string | null
  disabled: boolean
  groupIds: string[]
  twoFactor: { enabled: boolean; recoveryCodeCount: number } | null
  lockedOutUntil: string | null
  lastLoginDateTime: string | null
  loginCount: number
  creationDateTime: string | null
}

export interface UserGroup {
  id: string
  version: string
  name: string
  description: string | null
  userIds: string[]
  roleIds: string[]
  predefinedRoleIds: string[]
  isPredefined: boolean
}

export interface Role {
  id: string
  name: string
  description: string | null
  isAdministrator: boolean
  isLogin: boolean
}

export interface ApiToken {
  id: string
  userId: string
  userName: string | null
  description: string | null
  creationDateTime: string | null
  expirationDateTime: string | null
  lastUsedDateTime: string | null
  revoked: boolean
  isValid: boolean
}

export interface AuditEntry {
  id: number
  dateTime: string
  userId: string
  userName: string | null
  type: string
  success: boolean
  action: string | null
}

/** The rows of the lists. */
/** A keystore or truststore of the configuration. */
export interface CertificateStore {
  kind: 'keystore' | 'truststore' | 'directory-keystore' | 'directory-truststore'
  path: string | null
  error: string | null
  authority: { name: string; isDeprecated: boolean } | null
  expectedChainLength: number | null
  certificates: Certificate[]
}

export type ProblemLevel = 'error' | 'warning' | 'info'

export interface Problem {
  level: ProblemLevel
  title: string
  detail: string | null
  serviceGroupId: string | null
  endpoint: { serviceGroupId: string; documentTypeId: string; processId: string; endpointId: string } | null
}

export interface Configuration {
  sources: { name: string; valueCount: number }[]
  values: { key: string; value: string | null; isSecret: boolean; source: string | null }[]
}

export type IdentifierKind = 'document-types' | 'processes'

export interface IdentifierName {
  id: string
  name: string
  state: 'active' | 'deprecated' | 'removed'
  processIds: string[]
}

/** A login of the administration that has not ended. */
export interface Login {
  id: string
  userId: string
  userName: string
  login: string
  lastAccess: string
  address: string | null
  userAgent: string | null
  isCurrent: boolean
}

export type LogLevel = 'trace' | 'debug' | 'information' | 'warning' | 'error' | 'critical' | 'none'

export interface LogLevelRule {
  /** The start of the names of the loggers; empty = all others. */
  category: string
  provider: string | null
  level: LogLevel
  configured: LogLevel | null
  isSet: boolean
}

export interface CallStatistics {
  method: string
  target: string
  status: string
  count: number
  averageMilliseconds: number
  maxMilliseconds: number
}

export interface Statistics {
  node: string
  since: string
  requests: CallStatistics[]
  calls: CallStatistics[]
  cacheInvalidations: number
  tasks: { name: string; intervalSeconds: number; lastRun: string | null; error: string | null }[]
}

export interface DatabaseInformation {
  version: string
  size: number
  connectionCount: number
  maxConnections: number | null
  migrations: { id: string; kind: 'structure' | 'data'; time: string | null; success: boolean; error: string | null }[]
}

export interface FailedMail {
  id: string
  time: string
  subject: string
  body: string
  error: string
}

export interface MailState {
  node: string
  isConfigured: boolean
  host: string | null
  from: string | null
  to: string | null
  failed: FailedMail[]
}

export interface SystemInformationSection {
  title: string
  values: { name: string; value: string | null; isSecret: boolean }[]
}

export type HttpToolKind = 'sml' | 'directory' | 'otherSmp'

export interface HttpToolAnswer {
  node: string
  milliseconds: number
  error: string | null
  status: number | null
  httpVersion: string | null
  headers: { name: string; value: string }[]
  body: string | null
  isCut: boolean
}

export interface PortToolAnswer {
  node: string
  addresses: string[]
  ports: { port: number; isOpen: boolean; milliseconds: number; error: string | null }[]
}

export interface ListRows {
  '/service-groups': ServiceGroupSummary
  '/endpoints': ServiceInformation
  '/redirects': RedirectSummary
  '/business-cards': BusinessCardSummary
  '/access-points': AccessPoint
  '/transport-profiles': TransportProfile
  '/smls': Sml
  '/problems': Problem
  [path: `/identifier-names/${string}`]: IdentifierName
  '/sml/comparisons': Job
  '/migrations': Migration
  '/jobs': Job
  '/exports': Job
  [path: `/bulk-changes/${string}`]: BulkChangeValue
  '/users': User
  '/user-groups': UserGroup
  '/roles': Role
  '/logins': Login
  '/api-tokens': ApiToken
}
