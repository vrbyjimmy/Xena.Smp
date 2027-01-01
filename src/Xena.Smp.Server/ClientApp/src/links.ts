import type { RouteLocationRaw } from 'vue-router'

// The addresses of the pages. Identifiers are in the query: they have slashes and everything else.

export const serviceGroupLink = (id: string): RouteLocationRaw => ({ name: 'service-group', query: { id } })

export interface EndpointKey {
  serviceGroupId: string
  documentTypeId: string
  processId: string
  endpointId: string
}

export const endpointLink = (key: EndpointKey): RouteLocationRaw => ({ name: 'endpoint', query: { ...key } })

export const redirectLink = (serviceGroupId: string, documentTypeId: string): RouteLocationRaw => ({ name: 'redirect', query: { serviceGroupId, documentTypeId } })

export const businessCardLink = (serviceGroupId: string): RouteLocationRaw => ({ name: 'business-card', query: { serviceGroupId } })

/** What the public API answers for a service group, or for a document type of it. */
export function publicUrl(serviceGroupId: string, documentTypeId?: string): string {
  return '../' + encodeURIComponent(serviceGroupId) + (documentTypeId === undefined ? '' : '/services/' + encodeURIComponent(documentTypeId))
}

/** The result of a job: a comparison with the SML has a page of its own. */
export const jobLink = (job: { id: string; jobType: string }): RouteLocationRaw => ({ name: job.jobType === 'sml-sync' ? 'sml-comparison' : 'job', query: { id: job.id } })
