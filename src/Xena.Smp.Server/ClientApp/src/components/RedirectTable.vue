<script setup lang="ts">
import { call, type RedirectSummary } from '../api'
import { redirectLink, serviceGroupLink } from '../links'
import { ask, attempt, notify } from '../ui'
import IdentifierName from './IdentifierName.vue'

defineProps<{ redirects: readonly RedirectSummary[]; showServiceGroup?: boolean }>()
const emit = defineEmits<{ deleted: [] }>()

async function remove(r: RedirectSummary) {
  if (
    (await ask({ title: 'Delete the redirect?', text: `${r.serviceGroupId}\n${r.documentType.id}`, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', '/redirect', { serviceGroupId: r.serviceGroupId, documentTypeId: r.documentType.id })))
  ) {
    notify('The redirect was deleted.')
    emit('deleted')
  }
}
</script>

<template>
  <table class="list card">
    <thead>
      <tr><th v-if="showServiceGroup">Service group</th><th>Document type</th><th>Target URL</th><th><span class="hidden">Commands</span></th></tr>
    </thead>
    <tbody>
      <tr v-for="r in redirects" :key="r.serviceGroupId + ' ' + r.documentType.id">
        <td v-if="showServiceGroup" data-label="Service group"><RouterLink :to="serviceGroupLink(r.serviceGroupId)">{{ r.serviceGroupId }}</RouterLink></td>
        <td data-label="Document type"><RouterLink :to="redirectLink(r.serviceGroupId, r.documentType.id)">{{ r.documentType.id }}</RouterLink> <IdentifierName :id="r.documentType.id" /></td>
        <td data-label="Target URL">{{ r.targetUrl }}</td>
        <td class="commands"><button type="button" class="link danger" @click="remove(r)">Delete</button></td>
      </tr>
    </tbody>
  </table>
</template>
