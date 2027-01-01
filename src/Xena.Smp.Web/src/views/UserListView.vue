<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { get, type User, type UserGroup } from '../api'
import ListPage from '../components/ListPage.vue'
import { formatTime } from '../text'
import { attempt } from '../ui'

const groups = ref<UserGroup[]>([])
onMounted(() => attempt(async () => (groups.value = await get<UserGroup[]>('/user-groups'))))
const groupNames = (u: User) => u.groupIds.map((id) => groups.value.find((g) => g.id === id)?.name ?? id).join(', ')
const fullName = (u: User) => [u.firstName, u.lastName].filter(Boolean).join(' ')
</script>

<template>
  <ListPage title="Users" path="/users" search-label="Search by name or e-mail" empty="There is no user.">
    <template #commands><RouterLink class="button primary" :to="{ name: 'new-user' }">New user</RouterLink></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>User name</th><th>Name</th><th>User groups</th><th>Two-factor login</th><th>Last login</th></tr></thead>
        <tbody>
          <tr v-for="u in items" :key="u.id">
            <td data-label="User name">
              <RouterLink :to="{ name: 'user', query: { id: u.id } }">{{ u.userName }}</RouterLink> <span v-if="u.disabled" class="badge error">disabled</span>
              <span v-if="u.lockedOutUntil" class="badge warning">locked</span>
            </td>
            <td data-label="Name">{{ fullName(u) || '–' }}</td>
            <td data-label="User groups">{{ groupNames(u) || '–' }}</td>
            <td data-label="Two-factor login">{{ u.twoFactor?.enabled ? 'on' : 'off' }}</td>
            <td data-label="Last login">{{ formatTime(u.lastLoginDateTime) || 'never' }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
