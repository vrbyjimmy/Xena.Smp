<script setup lang="ts">
import { useTemplateRef } from 'vue'
import { call, type TransportProfile } from '../api'
import ListPage from '../components/ListPage.vue'
import { ask, attempt, notify } from '../ui'

async function createDefaults() {
  if (await attempt(() => call('POST', '/transport-profiles/defaults'))) {
    notify('All predefined transport profiles are here.')
    await list.value?.load()
  }
}

const list = useTemplateRef<{ load: () => Promise<void> }>('list')

async function remove(p: TransportProfile) {
  if ((await ask({ title: 'Delete the transport profile?', text: `${p.name}\n${p.id}`, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', '/transport-profile', { id: p.id })))) {
    notify('The transport profile was deleted.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage ref="list" title="Transport profiles" path="/transport-profiles" search-label="Search by name or ID" empty="There is no transport profile." :text-of="(p) => `${p.name} ${p.id}`">
    <template #commands><button type="button" @click="createDefaults">Add the predefined ones</button><RouterLink class="button primary" :to="{ name: 'new-transport-profile' }">New transport profile</RouterLink></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Name</th><th>ID</th><th><span class="hidden">Commands</span></th></tr></thead>
        <tbody>
          <tr v-for="p in items" :key="p.id">
            <td data-label="Name"><RouterLink :to="{ name: 'transport-profile', query: { id: p.id } }">{{ p.name }}</RouterLink> <span v-if="p.isDeprecated" class="badge warning">deprecated</span></td>
            <td data-label="ID">{{ p.id }}</td>
            <td class="commands"><button v-if="!p.isPredefined" type="button" class="link danger" @click="remove(p)">Delete</button></td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
