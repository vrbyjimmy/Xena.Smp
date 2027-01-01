<script setup lang="ts">
import { useRoute, useRouter } from 'vue-router'
import { call } from '../api'
import FormPage from '../components/FormPage.vue'
import ServiceGroupField from '../components/ServiceGroupField.vue'
import { useModel } from '../form'
import { notify } from '../ui'

const route = useRoute()
const router = useRouter()
const { model, isChanged, set } = useModel({ serviceGroupId: '' })
const load = async () => set({ serviceGroupId: String(route.query.serviceGroupId ?? '') })

async function save() {
  await call('POST', '/migrations/outbound', undefined, model.value)
  notify('The migration was started. Hand the migration key over to the other SMP.')
  return () => router.replace({ name: 'migrations', query: { search: model.value.serviceGroupId.trim() } })
}
</script>

<template>
  <FormPage title="Give a participant away" :load="load" :save="save" :is-changed="isChanged" save-label="Start">
    <section class="card">
      <ServiceGroupField v-model="model.serviceGroupId" />
    </section>
    <ol class="card steps">
      <li>Start the migration here: the SML makes the participant ready for it, and you get a migration key.</li>
      <li>Hand the participant ID and the key over to the operator of the other SMP. This SMP still answers for the participant.</li>
      <li>When the other SMP has taken it over, finish the migration in the list. The service group is deleted here then.</li>
    </ol>
  </FormPage>
</template>
