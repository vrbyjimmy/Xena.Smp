<script setup lang="ts">
import { useTemplateRef } from 'vue'
import { call, type Sml } from '../api'
import ListPage from '../components/ListPage.vue'
import { session } from '../session'
import { ask, attempt, notify } from '../ui'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')

async function remove(s: Sml) {
  if ((await ask({ title: 'Delete the SML?', text: `${s.displayName}\n${s.dnsZone}`, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', '/smls/' + encodeURIComponent(s.id))))) {
    notify('The SML was deleted.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage ref="list" title="SMLs" path="/smls" search-label="Search by name, zone or URL" empty="There is no SML." :text-of="(s) => `${s.displayName} ${s.dnsZone} ${s.managementServiceUrl}`">
    <template #commands><RouterLink v-if="session.user?.isAdministrator" class="button primary" :to="{ name: 'new-sml' }">New SML</RouterLink></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Name</th><th>DNS zone</th><th>URL</th><th><span class="hidden">Commands</span></th></tr></thead>
        <tbody>
          <tr v-for="s in items" :key="s.id">
            <td data-label="Name">
              <RouterLink :to="{ name: 'sml', query: { id: s.id } }">{{ s.displayName }}</RouterLink> <span v-if="s.isSelected" class="badge">selected in the settings</span>
              <span v-if="s.isDeprecated" class="badge warning">deprecated: use the SML of OpenPeppol instead</span>
            </td>
            <td data-label="DNS zone">{{ s.dnsZone }}</td>
            <td data-label="URL">{{ s.managementServiceUrl }}</td>
            <td class="commands"><button v-if="session.user?.isAdministrator && !s.isSelected" type="button" class="link danger" @click="remove(s)">Delete</button></td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
