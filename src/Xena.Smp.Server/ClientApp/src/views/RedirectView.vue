<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type FormOptions, type IdentifierInput, type Redirect, type RedirectValues } from '../api'
import CertificateInfo from '../components/CertificateInfo.vue'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import IdentifierFields from '../components/IdentifierFields.vue'
import ServiceGroupField from '../components/ServiceGroupField.vue'
import { useModel } from '../form'
import { publicUrl, redirectLink, serviceGroupLink } from '../links'
import { loadFormOptions } from '../options'
import { orNull } from '../text'
import { ask, attempt, notify } from '../ui'

interface Model extends RedirectValues {
  serviceGroupId: string
  documentType: IdentifierInput
}

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-redirect'
const serviceGroupId = String(route.query.serviceGroupId ?? '')
const documentTypeId = String(route.query.documentTypeId ?? '')
const empty: Model = { serviceGroupId, documentType: { scheme: null, value: '' }, targetUrl: null, subjectUniqueIdentifier: null, certificate: null, extension: null }
const { model, isChanged, set } = useModel<Model>(empty)
const options = ref<FormOptions>()
const current = shallowRef<Redirect>()

function show(r: Redirect) {
  current.value = r
  set({ serviceGroupId, documentType: { ...r.documentType }, targetUrl: r.targetUrl, subjectUniqueIdentifier: r.subjectUniqueIdentifier, certificate: r.certificate, extension: r.extension })
}

async function load() {
  options.value = await loadFormOptions()
  if (isNew && documentTypeId) {
    // a copy
    show(await get<Redirect>('/redirect', { serviceGroupId, documentTypeId }))
  } else if (isNew) {
    set({ ...empty, documentType: { scheme: options.value.documentType.default, value: '' } })
  } else {
    show(await get<Redirect>('/redirect', { serviceGroupId, documentTypeId }))
  }
}

async function save() {
  const m = model.value
  const values: RedirectValues = { targetUrl: m.targetUrl, subjectUniqueIdentifier: m.subjectUniqueIdentifier, certificate: orNull(m.certificate), extension: orNull(m.extension) }
  if (isNew) {
    const r = await call<Redirect>('POST', '/redirects', undefined, { serviceGroupId: m.serviceGroupId, documentType: m.documentType, ...values })
    notify('The redirect was created.')
    return () => router.replace(redirectLink(r.serviceGroupId, r.documentType.id))
  }

  show(await call<Redirect>('PUT', '/redirect', { serviceGroupId, documentTypeId }, { version: current.value!.version, ...values }))
  notify('The redirect was saved.')
}

async function remove() {
  if (
    (await ask({ title: 'Delete the redirect?', text: `${serviceGroupId}\n${documentTypeId}`, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', '/redirect', { serviceGroupId, documentTypeId })))
  ) {
    notify('The redirect was deleted.')
    set(model.value)
    await router.replace(serviceGroupLink(serviceGroupId))
  }
}
</script>

<template>
  <FormPage :title="isNew ? 'New redirect' : 'Redirect'" :subtitle="isNew ? null : serviceGroupId" :load="load" :save="save" :is-changed="isChanged">
    <template #commands>
      <template v-if="!isNew">
        <RouterLink class="button" :to="serviceGroupLink(serviceGroupId)">Service group</RouterLink>
        <a class="button" :href="publicUrl(serviceGroupId, documentTypeId)" target="_blank" rel="noopener">Public data</a>
        <RouterLink class="button" :to="{ name: 'new-redirect', query: { serviceGroupId, documentTypeId } }">Copy</RouterLink>
        <button type="button" class="danger" @click="remove">Delete</button>
      </template>
    </template>
    <section class="card">
      <template v-if="isNew && options">
        <ServiceGroupField v-model="model.serviceGroupId" />
        <IdentifierFields v-model="model.documentType" label="Document type ID" name="documentType" :options="options.documentType" known="document-types" />
      </template>
      <dl v-else class="facts"><dt>Document type</dt><dd>{{ documentTypeId }}</dd></dl>
      <FieldRow label="Target URL" name="targetUrl" required help="The address of the document type at the other SMP.">
        <template #default="{ field }"><input v-bind="field" v-model="model.targetUrl" type="url" placeholder="https://smp.example.org/iso6523-actorid-upis::9915:test/services/…" /></template>
      </FieldRow>
      <FieldRow label="Subject unique identifier" name="subjectUniqueIdentifier" required help="Of the certificate of the other SMP.">
        <template #default="{ field }"><input v-bind="field" v-model="model.subjectUniqueIdentifier" type="text" spellcheck="false" /></template>
      </FieldRow>
      <FieldRow label="Certificate" name="certificate" help="Of the other SMP; only OASIS BDXR SMP 2 uses it.">
        <template #default="{ field }">
          <textarea v-bind="field" v-model="model.certificate" class="code" rows="5" spellcheck="false" placeholder="-----BEGIN CERTIFICATE-----" />
          <CertificateInfo v-if="current?.certificateInfo && current.certificate === model.certificate" :certificate="current.certificateInfo" />
        </template>
      </FieldRow>
      <FieldRow label="Extension" name="extension" help="XML, or a JSON list of extensions. Usually empty.">
        <template #default="{ field }"><textarea v-bind="field" v-model="model.extension" class="code" rows="3" spellcheck="false" /></template>
      </FieldRow>
    </section>
  </FormPage>
</template>
