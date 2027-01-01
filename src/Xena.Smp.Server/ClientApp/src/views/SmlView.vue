<script setup lang="ts">
import { shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type Sml } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { session } from '../session'
import { notify } from '../ui'

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-sml'
// of a new one: the one to copy
const path = '/smls/' + encodeURIComponent(String(route.query.id ?? ''))
const { model, isChanged, set } = useModel({
  displayName: '', dnsZone: '', managementServiceUrl: '', urlSuffixManageSmp: '/manageservicemetadata', urlSuffixManageParticipant: '/manageparticipantidentifier', clientCertificateRequired: true,
})
const current = shallowRef<Sml>()

function show(s: Sml) {
  current.value = isNew ? undefined : s
  set({
    displayName: s.displayName, dnsZone: s.dnsZone, managementServiceUrl: s.managementServiceUrl, urlSuffixManageSmp: s.urlSuffixManageSmp,
    urlSuffixManageParticipant: s.urlSuffixManageParticipant, clientCertificateRequired: s.clientCertificateRequired,
  })
}

async function load() {
  if (route.query.id) {
    show(await get<Sml>(path))
  }
}

async function save() {
  if (isNew) {
    const s = await call<Sml>('POST', '/smls', undefined, model.value)
    notify('The SML was created.')
    return () => router.replace({ name: 'sml', query: { id: s.id } })
  }

  show(await call<Sml>('PUT', path, undefined, { version: current.value!.version, ...model.value }))
  notify('The SML was saved.')
}
</script>

<template>
  <FormPage :title="isNew ? 'New SML' : 'SML'" :subtitle="current?.displayName ?? null" :load="load" :save="save" :is-changed="isChanged" :is-read-only="!session.user?.isAdministrator">
    <template #commands><RouterLink v-if="!isNew && session.user?.isAdministrator" class="button" :to="{ name: 'new-sml', query: { id: current?.id } }">Copy</RouterLink></template>
    <p v-if="current?.isDeprecated" class="message warning">This SML is deprecated. Use the SML of OpenPeppol instead.</p>
    <p v-if="current?.isSelected" class="message">The settings select this SML: a change is used at once.</p>
    <section class="card">
      <FieldRow v-slot="{ field }" label="Name" name="displayName" required><input v-bind="field" v-model="model.displayName" type="text" /></FieldRow>
      <FieldRow v-slot="{ field }" label="DNS zone" name="dnsZone" required help="In which the participants of the SML are.">
        <input v-bind="field" v-model="model.dnsZone" type="text" spellcheck="false" autocapitalize="off" placeholder="participant.sml.example.org." />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="URL" name="managementServiceUrl" required help="Of the services that change the SML, without the ends below.">
        <input v-bind="field" v-model="model.managementServiceUrl" type="url" placeholder="https://sml.example.org/edelivery-sml" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="End for SMPs" name="urlSuffixManageSmp" help="Of the URL of the service that manages SMPs.">
        <input v-bind="field" v-model="model.urlSuffixManageSmp" type="text" spellcheck="false" autocapitalize="off" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="End for participants" name="urlSuffixManageParticipant" help="Of the URL of the service that manages participants.">
        <input v-bind="field" v-model="model.urlSuffixManageParticipant" type="text" spellcheck="false" autocapitalize="off" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Certificate" name="clientCertificateRequired">
        <label class="check"><input v-bind="field" v-model="model.clientCertificateRequired" type="checkbox" /> The SML asks for the certificate of this SMP</label>
      </FieldRow>
    </section>
  </FormPage>
</template>
