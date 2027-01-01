<script setup lang="ts">
import { shallowRef } from 'vue'
import { useRoute } from 'vue-router'
import { download, get, type Job } from '../api'
import ImportReportCard from '../components/ImportReportCard.vue'
import RecordPage from '../components/RecordPage.vue'
import { formatDuration, formatTime } from '../text'
import { attempt } from '../ui'

const route = useRoute()
const job = shallowRef<Job>()
const load = async () => (job.value = await get<Job>('/jobs/' + encodeURIComponent(String(route.query.id ?? ''))))
</script>

<template>
  <RecordPage title="Job" :subtitle="job?.description ?? null" :load="load">
    <template #commands>
      <button v-if="job?.jobType === 'service-group-export' && job.success" type="button" class="primary" @click="attempt(() => download(`/exports/${encodeURIComponent(job!.id)}/file`))">Download the file</button>
      <RouterLink class="button" :to="{ name: 'jobs' }">All jobs</RouterLink>
    </template>
    <template v-if="job">
      <dl class="card facts">
        <dt>Result</dt><dd><span class="badge" :class="job.success ? 'success' : 'error'">{{ job.success ? 'done' : 'failed' }}</span></dd>
        <dt>Start</dt><dd>{{ formatTime(job.start) }}</dd>
        <dt>Duration</dt><dd>{{ formatDuration(job.start, job.end) }}</dd>
        <dt>User</dt><dd>{{ job.userName ?? 'deleted user' }}</dd>
      </dl>
      <ImportReportCard v-if="job.jobType === 'service-group-import'" :job-id="job.id" />
      <pre v-else-if="job.result" class="card code">{{ job.result }}</pre>
    </template>
  </RecordPage>
</template>
