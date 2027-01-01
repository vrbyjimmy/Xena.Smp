<script setup lang="ts">
import type { AccessPoint } from '../api'
import ListPage from '../components/ListPage.vue'
import { session } from '../session'
import { formatDate, getValidity } from '../text'

const validityOf = (a: AccessPoint) => (a.certificateInfo?.isValid ? getValidity(a.certificateInfo.notBefore, a.certificateInfo.notAfter) : 'valid')
</script>

<template>
  <ListPage title="Access Points" path="/access-points" search-label="Search by name or URL" empty="There is no Access Point yet." :text-of="(a) => `${a.name} ${a.url}`">
    <template #commands><RouterLink v-if="session.user?.isAdministrator" class="button primary" :to="{ name: 'new-access-point' }">New Access Point</RouterLink></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Name</th><th>URL</th><th>Certificate valid to</th></tr></thead>
        <tbody>
          <tr v-for="a in items" :key="a.id">
            <td data-label="Name"><RouterLink :to="{ name: 'access-point', query: { id: a.id } }">{{ a.name }}</RouterLink></td>
            <td data-label="URL">{{ a.url ?? '–' }}</td>
            <td data-label="Certificate valid to">
              {{ a.certificateInfo?.isValid ? formatDate(a.certificateInfo.notAfter) : a.certificateInfo ? 'can not be read' : '–' }}
              <span v-if="validityOf(a) !== 'valid'" class="badge warning">{{ validityOf(a) === 'ended' ? 'expired' : 'not valid yet' }}</span>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
