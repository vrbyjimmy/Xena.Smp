<script setup lang="ts">
import { computed, ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type AccessPoint, type Endpoint, type EndpointValues, type FormOptions, type IdentifierInput, type TransportProfile } from '../api'
import CertificateInfo from '../components/CertificateInfo.vue'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import IdentifierFields from '../components/IdentifierFields.vue'
import ServiceGroupField from '../components/ServiceGroupField.vue'
import { useModel } from '../form'
import { endpointLink, publicUrl, serviceGroupLink, type EndpointKey } from '../links'
import { loadFormOptions } from '../options'
import { orNull, splitIdentifier } from '../text'
import { ask, attempt, notify } from '../ui'

interface Model extends EndpointValues {
  serviceGroupId: string
  documentType: IdentifierInput
  process: IdentifierInput
  transportProfile: string
  usesAccessPoint: boolean
}

const defaultTransportProfile = 'peppol-transport-as4-v2_0'
const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-endpoint'
const text = (name: string) => String(route.query[name] ?? '')

// of a new one: what it is for, and with an endpoint the one to copy
const key: EndpointKey = { serviceGroupId: text('serviceGroupId'), documentTypeId: text('documentTypeId'), processId: text('processId'), endpointId: text('endpointId') }
const empty: Model = {
  serviceGroupId: '', documentType: { scheme: null, value: '' }, process: { scheme: null, value: '' }, transportProfile: '', usesAccessPoint: false, accessPointId: null, url: null, certificate: null,
  validFrom: null, validTo: null, description: null, technicalContact: null, technicalInformation: null, requireBusinessLevelSignature: false, minimumAuthenticationLevel: null, extension: null,
}
const { model, isChanged, set } = useModel<Model>(empty)
const options = ref<FormOptions>()
const accessPoints = ref<AccessPoint[]>([])
const profiles = ref<TransportProfile[]>([])
const current = shallowRef<Endpoint>()
const accessPoint = computed(() => accessPoints.value.find((a) => a.id === model.value.accessPointId))

function toModel(e: Endpoint): Model {
  return {
    serviceGroupId: e.serviceGroupId, documentType: { scheme: e.documentType.scheme, value: e.documentType.value }, process: { scheme: e.process.scheme, value: e.process.value },
    transportProfile: e.transportProfile, usesAccessPoint: e.accessPointId !== null, accessPointId: e.accessPointId, url: e.url, certificate: e.certificate, validFrom: e.validFrom, validTo: e.validTo,
    description: e.description, technicalContact: e.technicalContact, technicalInformation: e.technicalInformation, requireBusinessLevelSignature: e.requireBusinessLevelSignature,
    minimumAuthenticationLevel: e.minimumAuthenticationLevel, extension: e.extension,
  }
}

function show(e: Endpoint) {
  current.value = e
  set(toModel(e))
}

async function load() {
  const [formOptions, points, transportProfiles, endpoint] = await Promise.all([
    loadFormOptions(), get<AccessPoint[]>('/access-points'), get<TransportProfile[]>('/transport-profiles'), key.endpointId ? get<Endpoint>('/endpoint', { ...key }) : null,
  ])
  options.value = formOptions
  accessPoints.value = points
  profiles.value = transportProfiles
  if (!isNew && endpoint) {
    show(endpoint)
  } else if (endpoint) {
    set(toModel(endpoint))
  } else {
    set({
      ...empty,
      serviceGroupId: key.serviceGroupId,
      documentType: key.documentTypeId ? splitIdentifier(key.documentTypeId) : { scheme: formOptions.documentType.default, value: '' },
      process: key.processId ? splitIdentifier(key.processId) : { scheme: formOptions.process.default, value: '' },
      transportProfile: transportProfiles.some((p) => p.id === defaultTransportProfile) ? defaultTransportProfile : '',
      usesAccessPoint: points.length > 0,
      accessPointId: points.length === 1 ? points[0]!.id : null,
    })
  }
}

async function save() {
  const m = model.value
  const values: EndpointValues = {
    // an empty one is refused with a message at the field
    accessPointId: m.usesAccessPoint ? (m.accessPointId ?? '') : null,
    url: m.usesAccessPoint ? null : m.url,
    certificate: m.usesAccessPoint ? null : m.certificate,
    validFrom: orNull(m.validFrom), validTo: orNull(m.validTo), description: m.description, technicalContact: m.technicalContact, technicalInformation: orNull(m.technicalInformation),
    requireBusinessLevelSignature: m.requireBusinessLevelSignature, minimumAuthenticationLevel: orNull(m.minimumAuthenticationLevel), extension: orNull(m.extension),
  }
  if (isNew) {
    const e = await call<Endpoint>('POST', '/endpoints', undefined, {
      serviceGroupId: m.serviceGroupId, documentType: m.documentType, process: m.process, transportProfile: m.transportProfile, ...values,
    })
    notify('The endpoint was created.')
    return () => router.replace(endpointLink({ serviceGroupId: e.serviceGroupId, documentTypeId: e.documentType.id, processId: e.process.id, endpointId: e.id }))
  }

  show(await call<Endpoint>('PUT', '/endpoint', { ...key }, { version: current.value!.version, ...values }))
  notify('The endpoint was saved.')
}

async function remove() {
  if (
    (await ask({ title: 'Delete the endpoint?', text: `${key.serviceGroupId}\n${key.documentTypeId}`, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', '/endpoint', { ...key })))
  ) {
    notify('The endpoint was deleted.')
    set(model.value)
    await router.replace(serviceGroupLink(key.serviceGroupId))
  }
}
</script>

<template>
  <FormPage :title="isNew ? 'New endpoint' : 'Endpoint'" :subtitle="isNew ? null : key.serviceGroupId" :load="load" :save="save" :is-changed="isChanged">
    <template #commands>
      <template v-if="!isNew">
        <RouterLink class="button" :to="serviceGroupLink(key.serviceGroupId)">Service group</RouterLink>
        <a class="button" :href="publicUrl(key.serviceGroupId, key.documentTypeId)" target="_blank" rel="noopener">Public data</a>
        <RouterLink class="button" :to="{ name: 'new-endpoint', query: { ...key } }">Copy</RouterLink>
        <button type="button" class="danger" @click="remove">Delete</button>
      </template>
    </template>
    <section class="card">
      <h2>What it is for</h2>
      <template v-if="isNew && options">
        <ServiceGroupField v-model="model.serviceGroupId" />
        <IdentifierFields v-model="model.documentType" label="Document type ID" name="documentType" :options="options.documentType" known="document-types" />
        <IdentifierFields v-model="model.process" label="Process ID" name="process" :options="options.process" known="processes" />
        <FieldRow v-slot="{ field }" label="Transport profile" name="transportProfile" required>
          <select v-bind="field" v-model="model.transportProfile">
            <option v-if="!model.transportProfile" value=""></option>
            <option v-for="p in profiles" :key="p.id" :value="p.id">{{ p.name }} ({{ p.id }}){{ p.isDeprecated ? ' – deprecated' : '' }}</option>
          </select>
        </FieldRow>
      </template>
      <dl v-else class="facts">
        <dt>Document type</dt><dd>{{ key.documentTypeId }}</dd>
        <dt>Process</dt><dd>{{ key.processId }}</dd>
        <dt>Transport profile</dt><dd>{{ profiles.find((p) => p.id === model.transportProfile)?.name ?? '' }} ({{ model.transportProfile }})</dd>
      </dl>
    </section>
    <section class="card">
      <h2>Where the documents go</h2>
      <FieldRow label="URL and certificate" group>
        <template #default="{ field }">
          <div v-bind="field" class="choices">
            <label class="check"><input v-model="model.usesAccessPoint" type="radio" :value="true" :disabled="accessPoints.length === 0 && !model.usesAccessPoint" /> of an Access Point</label>
            <label class="check"><input v-model="model.usesAccessPoint" type="radio" :value="false" /> of its own</label>
          </div>
        </template>
        <template v-if="accessPoints.length === 0" #help>There is no Access Point to choose yet.</template>
      </FieldRow>
      <template v-if="model.usesAccessPoint">
        <FieldRow v-slot="{ field }" label="Access Point" name="accessPointId" required>
          <select v-bind="field" v-model="model.accessPointId">
            <option v-if="!accessPoint" :value="model.accessPointId"></option>
            <option v-for="a in accessPoints" :key="a.id" :value="a.id">{{ a.name }}</option>
          </select>
        </FieldRow>
        <FieldRow v-if="accessPoint" label="URL" group><p class="text">{{ accessPoint.url ?? 'missing' }}</p></FieldRow>
        <FieldRow v-if="accessPoint?.certificateInfo" label="Certificate" group><CertificateInfo :certificate="accessPoint.certificateInfo" /></FieldRow>
      </template>
      <template v-else>
        <FieldRow v-slot="{ field }" label="URL" name="url" required><input v-bind="field" v-model="model.url" type="url" placeholder="https://ap.example.org/as4" /></FieldRow>
        <FieldRow v-slot="{ field }" label="Certificate" name="certificate" required>
          <textarea v-bind="field" v-model="model.certificate" class="code" rows="5" spellcheck="false" placeholder="-----BEGIN CERTIFICATE-----" />
          <CertificateInfo v-if="current?.certificateInfo && current.certificate === model.certificate" :certificate="current.certificateInfo" />
        </FieldRow>
      </template>
    </section>
    <section class="card">
      <h2>Details</h2>
      <FieldRow v-slot="{ field }" label="Valid from" name="validFrom"><input v-bind="field" v-model="model.validFrom" type="date" class="short" /></FieldRow>
      <FieldRow label="Valid to" name="validTo" help="It ends at the start of this day.">
        <template #default="{ field }"><input v-bind="field" v-model="model.validTo" type="date" class="short" /></template>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Description" name="description" required><input v-bind="field" v-model="model.description" type="text" /></FieldRow>
      <FieldRow label="Technical contact" name="technicalContact" required help="An e-mail address or the URL of a page.">
        <template #default="{ field }"><input v-bind="field" v-model="model.technicalContact" type="text" autocapitalize="off" /></template>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Technical information" name="technicalInformation"><input v-bind="field" v-model="model.technicalInformation" type="url" placeholder="https://example.org/docs" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Signature" name="requireBusinessLevelSignature">
        <label class="check"><input v-bind="field" v-model="model.requireBusinessLevelSignature" type="checkbox" /> A business level signature is required</label>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Minimum authentication level" name="minimumAuthenticationLevel"><input v-bind="field" v-model="model.minimumAuthenticationLevel" type="text" /></FieldRow>
      <FieldRow label="Extension" name="extension" help="XML, or a JSON list of extensions. Usually empty.">
        <template #default="{ field }"><textarea v-bind="field" v-model="model.extension" class="code" rows="3" spellcheck="false" /></template>
      </FieldRow>
    </section>
  </FormPage>
</template>
