<script setup lang="ts">
import { computed, useTemplateRef } from 'vue'
import { useRoute } from 'vue-router'
import { bulkChangeKinds, findBulkChange } from '../bulkChanges'
import FilterSelect from '../components/FilterSelect.vue'
import ListPage from '../components/ListPage.vue'
import { useRunning } from '../running'
import { formatTime, getValidity } from '../text'

const route = useRoute()
const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const kind = computed(() => findBulkChange(route.query.kind))
const { isRunning } = useRunning('bulkChange', () => list.value?.load())
</script>

<template>
  <ListPage :key="kind.value" ref="list" title="Bulk changes" :path="`/bulk-changes/${kind.value}`" :search-label="'Search by ' + kind.column" empty="There is nothing to change." :text-of="(v) => v.name" :filters="{ kind: 'url' }" :kinds="['kind']">
    <template #filters><FilterSelect label="Change" name="kind" :options="[...bulkChangeKinds]" resets="search" /></template>
    <template #above><p v-if="isRunning" class="message" role="status">A bulk change is running. What it changed appears here when it is done.</p></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>{{ kind.column }}</th><th v-if="kind.value === 'certificate'">Valid to</th><th>Service groups</th><th v-if="kind.value !== 'owner'">Endpoints</th></tr></thead>
        <tbody>
          <tr v-for="v in items" :key="v.key">
            <td :data-label="kind.column"><RouterLink v-if="v.key && (kind.value !== 'certificate' || v.certificate?.isValid)" :to="{ name: 'bulk-change', query: { kind: kind.value, key: v.key } }">{{ v.name }}</RouterLink><template v-else>{{ v.key ? v.name : 'none' }}</template></td>
            <td v-if="kind.value === 'certificate'" data-label="Valid to">
              {{ formatTime(v.certificate?.notAfter) }}
              <span v-if="v.certificate && getValidity(v.certificate.notBefore, v.certificate.notAfter) !== 'valid'" class="badge warning">not valid now</span>
            </td>
            <td data-label="Service groups">{{ v.serviceGroupCount }}</td>
            <td v-if="kind.value !== 'owner'" data-label="Endpoints">{{ v.endpointCount }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
