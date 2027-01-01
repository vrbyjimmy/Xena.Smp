<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { call, type FormOptions, type IdentifierInput, type InboundMigrationResult } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import IdentifierFields from '../components/IdentifierFields.vue'
import { useModel } from '../form'
import { loadFormOptions } from '../options'
import { notify } from '../ui'

const router = useRouter()
const { model, isChanged, set } = useModel<{ participant: IdentifierInput; migrationKey: string }>({ participant: { scheme: null, value: '' }, migrationKey: '' })
const options = ref<FormOptions>()

async function load() {
  options.value = await loadFormOptions()
  set({ participant: { scheme: options.value.participant.default, value: '' }, migrationKey: '' })
}

async function save() {
  const result = await call<InboundMigrationResult>('POST', '/migrations/inbound', undefined, model.value)
  if (result.success) {
    notify(result.serviceGroupCreated ? 'The participant was taken over, and its service group was created. Add its endpoints now.' : 'The participant was taken over.')
  } else {
    notify('The SML has assigned the participant to this SMP, but not everything was stored here. The log of the server tells why. Create the service group by hand, without the SML, if it is missing.', true)
  }

  return () => router.replace({ name: 'migrations', query: { direction: 'inbound' } })
}
</script>

<template>
  <FormPage title="Take a participant over" :load="load" :save="save" :is-changed="isChanged" save-label="Take over">
    <section class="card">
      <IdentifierFields v-if="options" v-model="model.participant" label="Participant ID" name="participant" :options="options.participant" placeholder="9915:test" />
      <FieldRow v-slot="{ field }" label="Migration key" name="migrationKey" required help="From the operator of the SMP that gives the participant away.">
        <input v-bind="field" v-model="model.migrationKey" type="text" class="code" spellcheck="false" autocapitalize="off" autocomplete="off" />
      </FieldRow>
    </section>
  </FormPage>
</template>
