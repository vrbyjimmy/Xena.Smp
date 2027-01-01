<script setup lang="ts">
import { shallowRef } from 'vue'
import { get, type Statistics } from '../api'
import RecordPage from '../components/RecordPage.vue'
import StatisticsTable from '../components/StatisticsTable.vue'
import { formatTime, plural } from '../text'
import { attempt } from '../ui'

const statistics = shallowRef<Statistics>()
const load = async () => (statistics.value = await get<Statistics>('/statistics'))
</script>

<template>
  <RecordPage title="Statistics" :subtitle="statistics ? `of the server ${statistics.node} since ${formatTime(statistics.since)}` : ''" :load="load">
    <template #commands><button type="button" @click="attempt(load)">Refresh</button></template>
    <template v-if="statistics">
      <p>Each server counts for itself, from its start. For all servers and over time there is OpenTelemetry, see the README.</p>
      <StatisticsTable title="Answered requests" target="Route" :calls="statistics.requests" empty="No request yet." />
      <StatisticsTable title="Calls of other servers" target="Server" :calls="statistics.calls" empty="No other server was called." />
      <section class="card" aria-labelledby="cache-title"><h2 id="cache-title">Cache</h2><p>{{ plural(statistics.cacheInvalidations, 'change') }} dropped cached data.</p></section>
      <div class="section-header"><h2>Repeated tasks</h2></div>
      <table class="list card">
        <thead><tr><th>Task</th><th>Every</th><th>Last run</th><th>Result</th></tr></thead>
        <tbody>
          <tr v-for="t in statistics.tasks" :key="t.name">
            <td data-label="Task">{{ t.name }}</td>
            <td data-label="Every">{{ t.intervalSeconds % 60 === 0 ? plural(t.intervalSeconds / 60, 'minute') : plural(t.intervalSeconds, 'second') }}</td>
            <td data-label="Last run">{{ formatTime(t.lastRun) || 'not yet' }}</td>
            <td data-label="Result"><template v-if="t.error"><span class="badge error">failed</span> {{ t.error }}</template><template v-else>{{ t.lastRun ? 'done' : '–' }}</template></td>
          </tr>
        </tbody>
      </table>
    </template>
  </RecordPage>
</template>
