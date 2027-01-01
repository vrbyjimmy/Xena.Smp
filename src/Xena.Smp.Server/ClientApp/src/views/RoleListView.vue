<script setup lang="ts">
import { ref } from 'vue'
import { get, type Role, type UserGroup } from '../api'
import ListPage from '../components/ListPage.vue'
import { useExtra } from '../form'

const groups = ref<UserGroup[]>([])
useExtra(async () => (groups.value = await get<UserGroup[]>('/user-groups')))
const groupsOf = (r: Role) => groups.value.filter((g) => g.roleIds.includes(r.id))
const describe = (r: Role) => (r.isAdministrator ? 'everything in the administration' : r.isLogin ? 'to log in to the administration, and to change the data' : 'nothing in this server')
</script>

<template>
  <ListPage title="Roles" path="/roles" empty="There is no role.">
    <template #above><p>The roles are given by the server. A user has those of its <RouterLink :to="{ name: 'user-groups' }">user groups</RouterLink>. The REST API needs no role for own service groups.</p></template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Name</th><th>Description</th><th>Allows</th><th>User groups</th></tr></thead>
        <tbody>
          <tr v-for="r in items" :key="r.id">
            <td data-label="Name">{{ r.name }}</td>
            <td data-label="Description">{{ r.description ?? '–' }}</td>
            <td data-label="Allows">{{ describe(r) }}</td>
            <td data-label="User groups"><template v-for="(g, i) in groupsOf(r)" :key="g.id">{{ i > 0 ? ', ' : '' }}<RouterLink :to="{ name: 'user-group', query: { id: g.id } }">{{ g.name }}</RouterLink></template><template v-if="groupsOf(r).length === 0">–</template></td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
