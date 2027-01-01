<script setup lang="ts">
import { shallowRef } from 'vue'
import { get, type DatabaseInformation } from '../api'
import FieldRow from '../components/FieldRow.vue'
import RecordPage from '../components/RecordPage.vue'
import { formatTime } from '../text'

const database = shallowRef<DatabaseInformation>()
const load = async () => (database.value = await get<DatabaseInformation>('/database'))
const size = (bytes: number) => `${(bytes / 1024 / 1024).toLocaleString('en-GB', { maximumFractionDigits: 1 })} MB`
</script>

<template>
  <RecordPage title="Database" :load="load">
    <template v-if="database">
      <section class="card">
        <FieldRow label="Version" group><div class="text">{{ database.version }}</div></FieldRow>
        <FieldRow label="Size" group><div class="text">{{ size(database.size) }}</div></FieldRow>
        <FieldRow label="Connections" group><div class="text">{{ database.connectionCount }} to this database; the server allows {{ database.maxConnections }} to all</div></FieldRow>
      </section>
      <div class="section-header"><h2>Migrations</h2></div>
      <table class="list card">
        <thead><tr><th>Migration</th><th>Kind</th><th>Time</th><th>Result</th></tr></thead>
        <tbody>
          <tr v-for="m in database.migrations" :key="`${m.kind} ${m.id} ${m.time}`">
            <td data-label="Migration">{{ m.id }}</td>
            <td data-label="Kind">{{ m.kind }}</td>
            <td data-label="Time">{{ formatTime(m.time) || '–' }}</td>
            <td data-label="Result"><template v-if="m.success">done</template><template v-else><span class="badge error">failed</span> {{ m.error }}</template></td>
          </tr>
        </tbody>
      </table>
    </template>
  </RecordPage>
</template>
