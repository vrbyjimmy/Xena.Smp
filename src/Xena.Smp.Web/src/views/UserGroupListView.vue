<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { get, type Role, type UserGroup } from '../api'
import ListPage from '../components/ListPage.vue'
import { attempt } from '../ui'

const roles = ref<Role[]>([])
onMounted(() => attempt(async () => (roles.value = await get<Role[]>('/roles'))))
const roleNames = (g: UserGroup) => g.roleIds.map((id) => roles.value.find((r) => r.id === id)?.name ?? id).join(', ')
</script>

<template>
  <ListPage title="User groups" path="/user-groups" search-label="Search by name" empty="There is no user group." :text-of="(g) => `${g.name} ${g.description ?? ''}`">
    <template #commands><RouterLink class="button primary" :to="{ name: 'new-user-group' }">New user group</RouterLink></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Name</th><th>Roles</th><th>Users</th></tr></thead>
        <tbody>
          <tr v-for="g in items" :key="g.id">
            <td data-label="Name"><RouterLink :to="{ name: 'user-group', query: { id: g.id } }">{{ g.name }}</RouterLink></td>
            <td data-label="Roles">{{ roleNames(g) || '–' }}</td>
            <td data-label="Users">{{ g.userIds.length }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
