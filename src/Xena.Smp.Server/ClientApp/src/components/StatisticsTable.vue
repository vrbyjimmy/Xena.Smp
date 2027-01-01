<script setup lang="ts">
import type { CallStatistics } from '../api'

defineProps<{ title: string; target: string; calls: CallStatistics[]; empty: string }>()
const milliseconds = (value: number) => (value < 10 ? value.toFixed(1) : Math.round(value).toLocaleString('en-GB')) + ' ms'
</script>

<template>
  <div class="section-header"><h2>{{ title }}</h2></div>
  <p v-if="calls.length === 0" class="empty">{{ empty }}</p>
  <table v-else class="list card">
    <thead><tr><th>Method</th><th>{{ target }}</th><th>Status</th><th>Count</th><th>Average</th><th>Longest</th></tr></thead>
    <tbody>
      <tr v-for="c in calls" :key="`${c.method} ${c.target} ${c.status}`">
        <td data-label="Method">{{ c.method }}</td>
        <td :data-label="target">{{ c.target }}</td>
        <td data-label="Status">{{ c.status }}</td>
        <td data-label="Count">{{ c.count.toLocaleString('en-GB') }}</td>
        <td data-label="Average">{{ milliseconds(c.averageMilliseconds) }}</td>
        <td data-label="Longest">{{ milliseconds(c.maxMilliseconds) }}</td>
      </tr>
    </tbody>
  </table>
</template>
