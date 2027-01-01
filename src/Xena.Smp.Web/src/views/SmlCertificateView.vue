<script setup lang="ts">
import { call } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { dayFromNow, orNull } from '../text'
import { ask, notify } from '../ui'

const { model, isChanged, set } = useModel({ certificate: '', migrationDate: '' })
const load = async () => undefined

async function save() {
  const day = model.value.migrationDate || 'the start of its validity'
  if (await ask({ title: 'Announce the certificate?', text: `This works only while the keystore still has the old certificate. From ${day} the SML accepts only the new one: change the keystore on that day, not before.`, action: 'Announce it' })) {
    await call('POST', '/sml/certificate', undefined, { certificate: model.value.certificate, migrationDate: orNull(model.value.migrationDate) })
    set({ certificate: '', migrationDate: '' })
    notify('The SML knows the new certificate.')
  }
}
</script>

<template>
  <FormPage title="SML certificate" :load="load" :save="save" :is-changed="isChanged" save-label="Announce">
    <section class="card">
      <FieldRow v-slot="{ field }" label="New certificate" name="certificate" required help="The public certificate in PEM format that this SMP will have next.">
        <textarea v-bind="field" v-model="model.certificate" class="code" rows="8" spellcheck="false" placeholder="-----BEGIN CERTIFICATE-----" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Used from" name="migrationDate" help="Within the validity of the certificate. Without a day it is the start of the validity.">
        <input v-bind="field" v-model="model.migrationDate" type="date" class="short" :min="dayFromNow(1)" />
      </FieldRow>
    </section>
  </FormPage>
</template>
