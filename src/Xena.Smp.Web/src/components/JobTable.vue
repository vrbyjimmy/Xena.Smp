<script setup lang="ts">
import type { Job } from '../api'
import { jobLink } from '../links'
import { formatDuration, formatTime } from '../text'

defineProps<{ jobs: readonly Job[] }>()
defineSlots<{ commands?: (props: { job: Job }) => unknown }>()
</script>

<template>
  <table class="list card">
    <thead><tr><th>Job</th><th>Start</th><th>Duration</th><th>User</th><th>Result</th><th v-if="$slots.commands"><span class="hidden">Commands</span></th></tr></thead>
    <tbody>
      <tr v-for="j in jobs" :key="j.id">
        <td data-label="Job"><RouterLink :to="jobLink(j)">{{ j.description || j.jobType }}</RouterLink></td>
        <td data-label="Start">{{ formatTime(j.start) }}</td>
        <td data-label="Duration">{{ formatDuration(j.start, j.end) }}</td>
        <td data-label="User">{{ j.userName ?? 'deleted user' }}</td>
        <td data-label="Result"><span class="badge" :class="j.success ? 'success' : 'error'">{{ j.success ? 'done' : 'failed' }}</span></td>
        <td v-if="$slots.commands" class="commands"><slot name="commands" :job="j" /></td>
      </tr>
    </tbody>
  </table>
</template>
