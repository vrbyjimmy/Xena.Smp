<script setup lang="ts">
import { computed, useTemplateRef } from 'vue'
import { useRoute } from 'vue-router'
import { call, type IdentifierKind } from '../api'
import FilterSelect from '../components/FilterSelect.vue'
import ListPage from '../components/ListPage.vue'
import { forgetIdentifierNames } from '../identifierNames'
import { session } from '../session'
import { attempt, notify } from '../ui'

const route = useRoute()
const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const kinds: { value: IdentifierKind; title: string }[] = [{ value: 'document-types', title: 'Document types' }, { value: 'processes', title: 'Processes' }]
const kind = computed(() => kinds.find((k) => k.value === route.query.kind)?.value ?? 'document-types')

async function reload() {
  if (await attempt(() => call('POST', '/identifier-names/reload'))) {
    forgetIdentifierNames()
    notify('This server has read the names again.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage :key="kind" ref="list" title="Names of identifiers" :path="`/identifier-names/${kind}`" search-label="Search by name or ID" empty="There are no names." :text-of="(n) => `${n.name} ${n.id} ${n.state}`" :filters="{ kind: 'document-types' }" :kinds="['kind']">
    <template #filters><FilterSelect label="Names of" name="kind" :options="kinds" resets="search" /></template>
    <template #commands><button v-if="session.user?.isAdministrator" type="button" @click="reload">Read again</button></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Name</th><th>ID</th><th>State</th></tr></thead>
        <tbody>
          <tr v-for="n in items" :key="n.id">
            <td data-label="Name">{{ n.name }}</td>
            <td data-label="ID">{{ n.id }}<template v-if="n.processIds.length > 0"><br /><small>Processes: {{ n.processIds.join(', ') }}</small></template></td>
            <td data-label="State"><span class="badge" :class="n.state === 'active' ? 'success' : 'warning'">{{ n.state }}</span></td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
