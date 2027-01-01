<script setup lang="ts">
import { call, get, type SystemMessage } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { notify } from '../ui'

const { model, isChanged, set } = useModel<SystemMessage>({ type: 'info', message: null })
const show = (m: SystemMessage) => set({ type: m.type, message: m.message })
const load = async () => show(await get<SystemMessage>('/system-message'))

async function save() {
  show(await call<SystemMessage>('PUT', '/system-message', undefined, model.value))
  notify(model.value.message ? 'The system message is shown to everybody.' : 'There is no system message any more.')
}
</script>

<template>
  <FormPage title="System message" :load="load" :save="save" :is-changed="isChanged">
    <section class="card">
      <FieldRow v-slot="{ field }" label="Message" name="message" help="Everybody sees it, before the login too. Empty = no message.">
        <textarea v-bind="field" v-model="model.message" rows="4" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Kind" name="type">
        <select v-bind="field" v-model="model.type" class="short"><option value="info">information</option><option value="success">success</option><option value="warning">warning</option><option value="error">error</option></select>
      </FieldRow>
    </section>
    <div v-if="model.message" class="message" :class="model.type"><p>{{ model.message }}</p></div>
  </FormPage>
</template>
