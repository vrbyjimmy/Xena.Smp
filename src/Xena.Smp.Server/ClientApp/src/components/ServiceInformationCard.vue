<script setup lang="ts">
import type { EndpointSummary, ServiceInformation } from '../api'
import { call } from '../api'
import { endpointLink, serviceGroupLink, type EndpointKey } from '../links'
import { formatDate, formatPeriod, getValidity, plural } from '../text'
import { ask, attempt, notify } from '../ui'
import IdentifierName from './IdentifierName.vue'

// A document type of a service group with the endpoints of its processes.
const props = defineProps<{ information: ServiceInformation; showServiceGroup?: boolean }>()
const emit = defineEmits<{ deleted: [] }>()

function key(processId: string, endpoint: EndpointSummary): EndpointKey {
  return { serviceGroupId: props.information.serviceGroupId, documentTypeId: props.information.documentType.id, processId, endpointId: endpoint.id }
}

async function remove(processId: string, endpoint: EndpointSummary) {
  if (
    (await ask({ title: 'Delete the endpoint?', text: `${endpoint.url ?? ''}\n${endpoint.transportProfile}`, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', '/endpoint', { ...key(processId, endpoint) })))
  ) {
    notify('The endpoint was deleted.')
    emit('deleted')
  }
}

async function removeAll(processId?: string) {
  const processes = props.information.processes.filter((p) => processId === undefined || p.process.id === processId)
  const count = processes.reduce((sum, p) => sum + p.endpoints.length, 0)
  if (
    (await ask({
      title: processId === undefined ? 'Delete the document type?' : 'Delete the process?',
      text: `${processId ?? props.information.documentType.id}\n\nIts ${plural(count, 'endpoint')} will be deleted too.`,
      action: 'Delete',
      isDangerous: true,
    })) &&
    (await attempt(() => call('DELETE', '/endpoints', { serviceGroupId: props.information.serviceGroupId, documentTypeId: props.information.documentType.id, processId })))
  ) {
    notify(`${plural(count, 'endpoint')} deleted.`)
    emit('deleted')
  }
}
</script>

<template>
  <section class="card service-information">
    <header>
      <div>
        <p v-if="showServiceGroup"><RouterLink :to="serviceGroupLink(information.serviceGroupId)">{{ information.serviceGroupId }}</RouterLink></p>
        <h3>{{ information.documentType.id }}</h3>
        <IdentifierName :id="information.documentType.id" />
      </div>
      <div class="commands">
        <RouterLink class="button" :to="{ name: 'new-endpoint', query: { serviceGroupId: information.serviceGroupId, documentTypeId: information.documentType.id } }">New endpoint</RouterLink>
        <button type="button" class="danger" @click="removeAll()">Delete document type</button>
      </div>
    </header>
    <div v-for="p in information.processes" :key="p.process.id" class="process">
      <div class="process-header">
        <div><h4>{{ p.process.id }}</h4><IdentifierName :id="p.process.id" /></div>
        <button v-if="information.processes.length > 1" type="button" class="link danger" @click="removeAll(p.process.id)">Delete process</button>
      </div>
      <table class="list">
        <thead>
          <tr><th>Transport profile</th><th>URL</th><th>Valid</th><th>Certificate until</th><th><span class="hidden">Commands</span></th></tr>
        </thead>
        <tbody>
          <tr v-for="e in p.endpoints" :key="e.id">
            <td data-label="Transport profile"><RouterLink :to="endpointLink(key(p.process.id, e))">{{ e.transportProfile }}</RouterLink></td>
            <td data-label="URL">{{ e.url }} <span v-if="e.accessPointName" class="badge">Access Point {{ e.accessPointName }}</span></td>
            <td data-label="Valid">
              {{ formatPeriod(e.validFrom, e.validTo) }}
              <span v-if="getValidity(e.startsAt, e.endsAt) !== 'valid'" class="badge warning">{{ getValidity(e.startsAt, e.endsAt) === 'ended' ? 'ended' : 'not yet' }}</span>
            </td>
            <td data-label="Certificate until">
              {{ formatDate(e.certificateNotAfter) || 'unknown' }}
              <span v-if="getValidity(null, e.certificateNotAfter) === 'ended'" class="badge warning">expired</span>
            </td>
            <td class="commands">
              <RouterLink :to="{ name: 'new-endpoint', query: { ...key(p.process.id, e) } }">Copy</RouterLink>
              <button type="button" class="link danger" @click="remove(p.process.id, e)">Delete</button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>
</template>
