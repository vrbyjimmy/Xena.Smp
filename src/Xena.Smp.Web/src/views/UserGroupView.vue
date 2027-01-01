<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type Role, type UserGroup } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { orNull } from '../text'
import { ask, attempt, notify } from '../ui'

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-user-group'
const path = '/user-groups/' + encodeURIComponent(String(route.query.id ?? ''))
const { model, isChanged, set } = useModel({ name: '', description: null as string | null, roleIds: [] as string[] })
const roles = ref<Role[]>([])
const current = shallowRef<UserGroup>()

function show(g: UserGroup) {
  current.value = g
  set({ name: g.name, description: g.description, roleIds: [...g.roleIds] })
}

async function load() {
  roles.value = await get<Role[]>('/roles')
  if (!isNew) {
    show(await get<UserGroup>(path))
  }
}

async function save() {
  const values = { name: model.value.name, description: orNull(model.value.description), roleIds: model.value.roleIds }
  if (isNew) {
    const g = await call<UserGroup>('POST', '/user-groups', undefined, values)
    notify('The user group was created.')
    return () => router.replace({ name: 'user-group', query: { id: g.id } })
  }

  show(await call<UserGroup>('PUT', path, undefined, { version: current.value!.version, ...values }))
  notify('The user group was saved.')
}

async function remove() {
  if (
    (await ask({ title: 'Delete the user group?', text: `${current.value!.name}\n\nIts users lose the rights it gives them.`, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', path)))
  ) {
    notify('The user group was deleted.')
    set(model.value)
    await router.replace({ name: 'user-groups' })
  }
}
</script>

<template>
  <FormPage :title="isNew ? 'New user group' : 'User group'" :subtitle="current?.name ?? null" :load="load" :save="save" :is-changed="isChanged">
    <template #commands><button v-if="current && !current.isPredefined" type="button" class="danger" @click="remove">Delete</button></template>
    <section class="card">
      <FieldRow v-slot="{ field }" label="Name" name="name" required><input v-bind="field" v-model="model.name" type="text" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Description" name="description"><textarea v-bind="field" v-model="model.description" rows="2" /></FieldRow>
      <FieldRow label="Roles" name="roleIds" group>
        <template #default="{ field }">
          <div v-bind="field">
            <div v-for="r in roles" :key="r.id">
              <label class="check"><input v-model="model.roleIds" type="checkbox" :value="r.id" :disabled="current?.predefinedRoleIds.includes(r.id) && current.roleIds.includes(r.id)" /> {{ r.name }}</label>
            </div>
          </div>
        </template>
        <template #help>“Administrator” may do everything, “Config user” may log in to the administration, “Writable REST API access” may change data by the REST API.</template>
      </FieldRow>
      <FieldRow v-if="current" label="Users" group><p class="text">{{ current.userIds.length }}. The groups of a user are chosen on the page of the user.</p></FieldRow>
    </section>
  </FormPage>
</template>
