<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import type { Problem, ProblemLevel } from '../api'
import FilterSelect from '../components/FilterSelect.vue'
import ListPage from '../components/ListPage.vue'
import { endpointLink, serviceGroupLink } from '../links'

const route = useRoute()
const level = computed(() => String(route.query.level ?? ''))
const levels: { value: '' | ProblemLevel; title: string }[] = [{ value: '', title: 'all' }, { value: 'error', title: 'errors' }, { value: 'warning', title: 'warnings' }, { value: 'info', title: 'notes' }]
const names: Record<ProblemLevel, string> = { error: 'error', warning: 'warning', info: 'note' }
const textOf = (p: Problem) => [p.title, p.detail, p.serviceGroupId, p.endpoint?.documentTypeId].join(' ')
</script>

<template>
  <ListPage title="Tasks and problems" path="/problems" search-label="Search" empty="Everything is in order." :text-of="textOf" :filters="{ level: '' }" :matches="(p) => level === '' || p.level === level">
    <template #filters><FilterSelect label="Show" name="level" :options="levels" /></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Level</th><th>Problem</th><th>Where</th></tr></thead>
        <tbody>
          <tr v-for="(p, i) in items" :key="i">
            <td data-label="Level"><span class="badge" :class="p.level">{{ names[p.level] }}</span></td>
            <td data-label="Problem">{{ p.title }}<template v-if="p.detail"><br /><small>{{ p.detail }}</small></template></td>
            <td :data-label="p.serviceGroupId ? 'Where' : undefined">
              <RouterLink v-if="p.serviceGroupId" :to="p.endpoint ? endpointLink(p.endpoint) : serviceGroupLink(p.serviceGroupId)">{{ p.serviceGroupId }}</RouterLink>
              <template v-if="p.endpoint"><br /><small>{{ p.endpoint.documentTypeId }}</small></template>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
