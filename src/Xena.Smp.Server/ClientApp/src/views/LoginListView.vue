<script setup lang="ts">
import { useTemplateRef } from 'vue'
import { call, type Login } from '../api'
import ListPage from '../components/ListPage.vue'
import { formatTime } from '../text'
import { ask, attempt, notify } from '../ui'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')

async function end(l: Login) {
  if ((await ask({ title: 'End this login?', text: `${l.userName} has to log in again there, and what is not saved is kept on the page.`, action: 'End it', isDangerous: true }))
    && (await attempt(() => call('DELETE', '/logins/' + encodeURIComponent(l.id))))) {
    notify('The login was ended.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage ref="list" title="Logins" path="/logins" search-label="Search by user, address or browser" empty="Nobody is logged in." :text-of="(l) => `${l.userName} ${l.address ?? ''} ${l.userAgent ?? ''}`">
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>User</th><th>Since</th><th>Last used</th><th>Address</th><th>Browser</th><th></th></tr></thead>
        <tbody>
          <tr v-for="l in items" :key="l.id">
            <td data-label="User"><RouterLink :to="{ name: 'user', query: { id: l.userId } }">{{ l.userName }}</RouterLink></td>
            <td data-label="Since">{{ formatTime(l.login) }}</td>
            <td data-label="Last used">{{ formatTime(l.lastAccess) }}</td>
            <td data-label="Address">{{ l.address ?? '–' }}</td>
            <td data-label="Browser">{{ l.userAgent ?? '–' }}</td>
            <td><span v-if="l.isCurrent" class="badge">this one</span><button v-else type="button" class="link danger" @click="end(l)">End</button></td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
