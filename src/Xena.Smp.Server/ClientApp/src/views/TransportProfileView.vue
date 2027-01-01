<script setup lang="ts">
import { useRoute, useRouter } from 'vue-router'
import { ApiError, call, get, type TransportProfile } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { notify } from '../ui'

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-transport-profile'
// of a new one: the one to copy
const id = String(route.query.id ?? '')
const { model, isChanged, set } = useModel({ id: '', name: '', isDeprecated: false })
const show = (p: TransportProfile) => set({ id: p.id, name: p.name, isDeprecated: p.isDeprecated })

async function load() {
  if (id) {
    const profile = (await get<TransportProfile[]>('/transport-profiles')).find((p) => p.id === id)
    if (!profile) {
      throw new ApiError(404, [{ code: 'NotFound', message: 'The transport profile does not exist' }])
    }

    show(profile)
  }
}

async function save() {
  if (isNew) {
    await call('POST', '/transport-profiles', undefined, model.value)
    notify('The transport profile was created.')
    return () => router.replace({ name: 'transport-profiles' })
  }

  show(await call<TransportProfile>('PUT', '/transport-profile', { id }, { name: model.value.name, isDeprecated: model.value.isDeprecated }))
  notify('The transport profile was saved.')
}
</script>

<template>
  <FormPage :title="isNew ? 'New transport profile' : 'Transport profile'" :subtitle="isNew ? null : id" :load="load" :save="save" :is-changed="isChanged">
    <template #commands><RouterLink v-if="!isNew" class="button" :to="{ name: 'new-transport-profile', query: { id } }">Copy</RouterLink></template>
    <section class="card">
      <FieldRow v-if="isNew" v-slot="{ field }" label="ID" name="id" required help="As it is in the service metadata. It can not be changed later.">
        <input v-bind="field" v-model="model.id" type="text" spellcheck="false" autocapitalize="off" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Name" name="name" required><input v-bind="field" v-model="model.name" type="text" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Deprecated" name="isDeprecated">
        <label class="check"><input v-bind="field" v-model="model.isDeprecated" type="checkbox" /> Not to be used for new endpoints</label>
      </FieldRow>
    </section>
  </FormPage>
</template>
