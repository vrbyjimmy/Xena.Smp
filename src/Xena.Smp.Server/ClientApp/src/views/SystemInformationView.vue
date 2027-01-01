<script setup lang="ts">
import { computed, ref, shallowRef } from 'vue'
import { get, type SystemInformationSection } from '../api'
import RecordPage from '../components/RecordPage.vue'

const sections = shallowRef<SystemInformationSection[]>([])
const search = ref('')
const load = async () => (sections.value = await get<SystemInformationSection[]>('/system-information'))
const words = computed(() => search.value.trim().toLowerCase())
const found = computed(() =>
  sections.value.map((s) => ({ ...s, values: s.values.filter((v) => `${v.name} ${v.value ?? ''}`.toLowerCase().includes(words.value)) })).filter((s) => s.values.length > 0))
</script>

<template>
  <RecordPage title="System information" subtitle="of the server that answered" :load="load">
    <template #commands><input v-model="search" type="search" class="search-field" aria-label="Search by name or value" placeholder="Search by name or value" /></template>
    <details v-for="(s, i) in found" :key="s.title" class="card" :open="i === 0 || words !== ''">
      <summary><h2>{{ s.title }} ({{ s.values.length }})</h2></summary>
      <table class="list">
        <thead><tr><th>Name</th><th>Value</th></tr></thead>
        <tbody>
          <tr v-for="(v, n) in s.values" :key="n">
            <td data-label="Name">{{ v.name }}</td>
            <td data-label="Value"><em v-if="v.isSecret">secret</em><em v-else-if="!v.value">empty</em><template v-else>{{ v.value }}</template></td>
          </tr>
        </tbody>
      </table>
    </details>
    <p v-if="found.length === 0" class="empty">Nothing was found.</p>
  </RecordPage>
</template>
