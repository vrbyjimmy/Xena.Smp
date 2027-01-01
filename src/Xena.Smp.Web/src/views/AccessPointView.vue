<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type AccessPoint } from '../api'
import CertificateInfo from '../components/CertificateInfo.vue'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { session } from '../session'
import { plural } from '../text'
import { ask, attempt, notify } from '../ui'

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-access-point'
const id = String(route.query.id ?? '')
const path = '/access-points/' + encodeURIComponent(id)
const { model, isChanged, set } = useModel({ name: '', url: '' as string | null, certificate: '' as string | null })
const current = shallowRef<AccessPoint>()
const endpointCount = ref(0)

function show(a: AccessPoint) {
  current.value = a
  set({ name: a.name, url: a.url, certificate: a.certificate })
}

const loadCount = async () => (endpointCount.value = (await get<{ count: number }>(path + '/endpoint-count')).count)

async function load() {
  if (!isNew) {
    show(await get<AccessPoint>(path))
    await loadCount()
  }
}

async function save() {
  if (isNew) {
    const a = await call<AccessPoint>('POST', '/access-points', undefined, model.value)
    notify('The Access Point was created.')
    return () => router.replace({ name: 'access-point', query: { id: a.id } })
  }

  show(await call<AccessPoint>('PUT', path, undefined, { version: current.value!.version, ...model.value }))
  notify('The Access Point was saved.')
}

async function useForMatching() {
  const answer = await ask({
    title: 'Use it in all matching endpoints?',
    text: 'All endpoints with the certificate of this Access Point will use it. From then on their URL and certificate are changed here.',
    action: 'Use it',
    option: 'Only endpoints that have its URL too',
    optionValue: true,
  })
  if (answer) {
    await attempt(async () => {
      const { count } = await call<{ count: number }>('POST', path + '/use-for-matching-endpoints', undefined, { requireSameUrl: answer.option })
      notify(count === 0 ? 'No other endpoint matches.' : `${plural(count, 'endpoint')} changed.`)
      await loadCount()
    })
  }
}

async function remove() {
  if ((await ask({ title: 'Delete the Access Point?', text: current.value!.name, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', path)))) {
    notify('The Access Point was deleted.')
    set(model.value)
    await router.replace({ name: 'access-points' })
  }
}
</script>

<template>
  <FormPage :title="isNew ? 'New Access Point' : 'Access Point'" :subtitle="current?.name ?? null" :load="load" :save="save" :is-changed="isChanged" :is-read-only="!session.user?.isAdministrator">
    <template #commands>
      <template v-if="!isNew && session.user?.isAdministrator">
        <button type="button" :disabled="isChanged" @click="useForMatching">Use in matching endpoints</button>
        <button v-if="endpointCount === 0" type="button" class="danger" @click="remove">Delete</button>
      </template>
    </template>
    <section class="card">
      <FieldRow v-slot="{ field }" label="Name" name="name" required help="Letters, digits, dots, dashes and underscores. The REST API names the Access Point by it.">
        <input v-bind="field" v-model="model.name" type="text" spellcheck="false" autocapitalize="off" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="URL" name="url" required><input v-bind="field" v-model="model.url" type="url" placeholder="https://ap.example.org/as4" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Certificate" name="certificate" required>
        <textarea v-bind="field" v-model="model.certificate" class="code" rows="6" spellcheck="false" placeholder="-----BEGIN CERTIFICATE-----" />
        <CertificateInfo v-if="current?.certificateInfo && current.certificate === model.certificate" :certificate="current.certificateInfo" />
      </FieldRow>
      <FieldRow v-if="!isNew" label="Used by" group><p class="text">{{ plural(endpointCount, 'endpoint') }}{{ endpointCount > 0 ? '. A change of the URL or certificate changes all of them.' : '' }}</p></FieldRow>
    </section>
  </FormPage>
</template>
