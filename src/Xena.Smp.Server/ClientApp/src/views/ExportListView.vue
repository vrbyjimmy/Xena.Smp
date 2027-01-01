<script setup lang="ts">
import { useTemplateRef } from 'vue'
import { call, download, type Job } from '../api'
import JobTable from '../components/JobTable.vue'
import ListPage from '../components/ListPage.vue'
import { useRunning } from '../running'
import { ask, attempt, notify } from '../ui'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const { isRunning } = useRunning('export', () => list.value?.load())
const save = (job: Job) => attempt(() => download(`/exports/${encodeURIComponent(job.id)}/file`))

async function remove(job: Job) {
  if ((await ask({ title: 'Delete the file?', text: job.description, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', '/jobs/' + encodeURIComponent(job.id))))) {
    notify('The file was deleted.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage ref="list" title="Files of exports" path="/exports" empty="There is no file yet.">
    <template #commands><RouterLink class="button primary" :to="{ name: 'exchange' }">New export</RouterLink></template>
    <template #above><p v-if="isRunning" class="message" role="status">An export is running. Its file appears here when it is done.</p></template>
    <template #default="{ items }">
      <JobTable :jobs="items">
        <template #commands="{ job }">
          <button v-if="job.success" type="button" class="link" @click="save(job)">Download</button>
          <button type="button" class="link danger" @click="remove(job)">Delete</button>
        </template>
      </JobTable>
    </template>
  </ListPage>
</template>
