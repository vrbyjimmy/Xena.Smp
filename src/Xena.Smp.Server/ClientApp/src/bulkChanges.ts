import type { BulkChangeKind } from './api'

/** The bulk changes, and how their values are named. */
export const bulkChangeKinds: readonly { value: BulkChangeKind; title: string; column: string }[] = [
  { value: 'url', title: 'URL of endpoints', column: 'URL' },
  { value: 'certificate', title: 'Certificate of endpoints', column: 'Certificate' },
  { value: 'technicalcontacturl', title: 'Technical contact of endpoints', column: 'Technical contact' },
  { value: 'servicevalidity', title: 'Validity of endpoints', column: 'Document type' },
  { value: 'owner', title: 'Owner of service groups', column: 'Owner' },
]

export const findBulkChange = (kind: unknown) => bulkChangeKinds.find((k) => k.value === kind) ?? bulkChangeKinds[0]!
