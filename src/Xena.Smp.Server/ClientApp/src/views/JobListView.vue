<script setup lang="ts">
import { useTemplateRef } from 'vue'
import { call, type Job } from '../api'
import { application } from '../application'
import FilterSelect from '../components/FilterSelect.vue'
import JobTable from '../components/JobTable.vue'
import ListPage from '../components/ListPage.vue'
import { useRunning } from '../running'
import { ask, attempt, notify } from '../ui'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const types = [
  { value: '', title: 'all' },
  { value: 'sml-sync', title: 'SML comparison' },
  { value: 'sml-repair', title: 'SML repair' },
  { value: 'directory-push', title: `${application.directoryName}` },
  { value: 'service-group-import', title: 'import' },
  { value: 'service-group-export', title: 'export' },
  { value: 'bulk-change-url', title: 'bulk change of the URL' },
  { value: 'bulk-change-technicalcontacturl', title: 'bulk change of the technical contact' },
  { value: 'bulk-change-servicevalidity', title: 'bulk change of the validity' },
  { value: 'bulk-change-certificate', title: 'bulk change of the certificate' },
  { value: 'bulk-change-owner', title: 'bulk change of the owner' },
]
const reload = () => list.value?.load()
const { isRunning: isSmlRunning } = useRunning('sml', reload)
const { isRunning: isPushRunning } = useRunning('directoryPush', reload)
const { isRunning: isImportRunning } = useRunning('import', reload)
const { isRunning: isExportRunning } = useRunning('export', reload)
const { isRunning: isBulkChangeRunning } = useRunning('bulkChange', reload)

async function remove(j: Job) {
  if ((await ask({ title: 'Delete the result?', text: j.description, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', '/jobs/' + encodeURIComponent(j.id))))) {
    notify('The result was deleted.')
    await reload()
  }
}
</script>

<template>
  <ListPage ref="list" title="Jobs" path="/jobs" empty="No job has run yet." :filters="{ type: '' }">
    <template #filters><FilterSelect label="Kind" name="type" :options="types" /></template>
    <template #above>
      <p v-if="isSmlRunning" class="message" role="status">A comparison with the SML or a repair is running.</p>
      <p v-if="isPushRunning" class="message" role="status">All business cards are being sent to the {{ application.directoryName }}.</p>
      <p v-if="isImportRunning" class="message" role="status">An import of service groups is running.</p>
      <p v-if="isExportRunning" class="message" role="status">An export of service groups is running.</p>
      <p v-if="isBulkChangeRunning" class="message" role="status">A bulk change is running.</p>
    </template>
    <template #default="{ items }">
      <JobTable :jobs="items"><template #commands="{ job }"><button type="button" class="link danger" @click="remove(job)">Delete</button></template></JobTable>
    </template>
  </ListPage>
</template>
