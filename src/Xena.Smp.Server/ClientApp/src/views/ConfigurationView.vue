<script setup lang="ts">
import { computed, ref, shallowRef } from 'vue'
import { get, type Configuration } from '../api'
import RecordPage from '../components/RecordPage.vue'

const configuration = shallowRef<Configuration>()
const load = async () => (configuration.value = await get<Configuration>('/configuration'))
const search = ref('')
const found = computed(() => configuration.value?.values.filter((v) => `${v.key} ${v.value ?? ''} ${v.source ?? ''}`.toLowerCase().includes(search.value.trim().toLowerCase())) ?? [])
</script>

<template>
  <RecordPage title="Configuration" subtitle="of the server that answered" :load="load">
    <template #commands><input v-model="search" type="search" class="search-field" aria-label="Search by key or value" placeholder="Search by key or value" /></template>
    <template v-if="configuration">
      <p>What is not here has its default, see the README. A change of the configuration needs a restart; the settings that can be changed while the server runs are in <RouterLink :to="{ name: 'settings' }">Settings</RouterLink>.</p>
      <table class="list card">
        <thead><tr><th>Key</th><th>Value</th><th>Source</th></tr></thead>
        <tbody>
          <tr v-for="v in found" :key="v.key">
            <td data-label="Key">{{ v.key }}</td>
            <td data-label="Value"><em v-if="v.isSecret">secret</em><em v-else-if="!v.value">empty</em><template v-else>{{ v.value }}</template></td>
            <td data-label="Source">{{ v.source }}</td>
          </tr>
        </tbody>
      </table>
      <p v-if="found.length === 0" class="empty">Nothing was found.</p>
      <section class="card" aria-labelledby="sources-title">
        <h2 id="sources-title">Sources</h2>
        <p>The first one that has a value wins.</p>
        <ol><li class="text" v-for="(s, i) in configuration.sources" :key="i">{{ s.name }}: {{ s.valueCount }} of these values</li></ol>
      </section>
    </template>
  </RecordPage>
</template>
