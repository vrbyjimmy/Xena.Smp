<script setup lang="ts">
import { computed, ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, getAll, type BulkChangeDetail, type Owner, type StartedJob } from '../api'
import { findBulkChange } from '../bulkChanges'
import CertificateInfo from '../components/CertificateInfo.vue'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { useRunning } from '../running'
import { plural } from '../text'
import { ask, notify } from '../ui'

const route = useRoute()
const router = useRouter()
const kind = findBulkChange(route.query.kind)
const detail = shallowRef<BulkChangeDetail>()
const owners = shallowRef<Owner[]>([])
const isOwner = kind.value === 'owner'
// what is left empty is refused by the server
const empty = { value: '', serviceGroupId: '', changeFrom: 'keep', from: '', changeTo: 'keep', to: '', selected: [] as string[] }
const { model, isChanged, set } = useModel({ ...empty })
const search = ref('')
const maxShown = 200
const found = computed(() => detail.value?.serviceGroupIds.filter((id) => id.toLowerCase().includes(search.value.trim().toLowerCase())) ?? [])
const isAll = computed({
  get: () => model.value.selected.length === detail.value?.serviceGroupIds.length,
  set: (v) => (model.value.selected = v ? [...(detail.value?.serviceGroupIds ?? [])] : []),
})
const { isRunning } = useRunning('bulkChange', () => undefined)
const actions = [{ value: 'keep', title: 'stays as it is' }, { value: 'set', title: 'is set to' }, { value: 'clear', title: 'is removed' }]

async function load() {
  ;[detail.value, owners.value] = await Promise.all([
    get<BulkChangeDetail>(`/bulk-changes/${kind.value}/value`, { key: String(route.query.key ?? '') }),
    isOwner ? getAll<Owner>('/owners') : [],
  ])
  set({ ...empty, selected: [...detail.value.serviceGroupIds] })
}

function request(): Record<string, unknown> {
  const m = model.value
  const old = detail.value!.text
  const only = m.serviceGroupId ? { serviceGroupID: m.serviceGroupId } : {}
  switch (kind.value) {
    case 'owner':
      // all of them: also those it has got meanwhile
      return { oldOwnerID: old, newOwnerID: m.value, ...(isAll.value ? {} : { serviceGroupIDs: m.selected }) }
    case 'certificate':
      return { oldCertificate: old, newCertificate: m.value }
    case 'servicevalidity':
      // an empty date would remove it
      if ((m.changeFrom === 'set' && !m.from) || (m.changeTo === 'set' && !m.to)) {
        throw new Error('The date is missing.')
      }

      return {
        documentTypeID: old,
        ...only,
        ...(m.changeFrom === 'keep' ? {} : { serviceActivationDate: m.changeFrom === 'set' ? m.from : null }),
        ...(m.changeTo === 'keep' ? {} : { serviceExpirationDate: m.changeTo === 'set' ? m.to : null }),
      }
    default:
      return { oldURL: old, newURL: m.value.trim(), ...only }
  }
}

async function save() {
  const body = request()
  const v = detail.value!.value
  const what = isOwner && isAll.value ? 'All service groups of ' + v.name
    : isOwner ? plural(model.value.selected.length, 'service group')
    : model.value.serviceGroupId ? 'The endpoints of ' + model.value.serviceGroupId
    : `${plural(v.endpointCount ?? 0, 'endpoint')} of ${plural(v.serviceGroupCount, 'service group')}`
  if (!(await ask({ title: 'Change all of them?', text: what, action: 'Change', isDangerous: true }))) {
    return
  }

  await call<StartedJob>('POST', '/bulk-changes/' + kind.value, undefined, body)
  return () => {
    notify('The change was started. Its result will be in the jobs.')
    return router.push({ name: 'bulk-changes', query: kind.value === 'url' ? {} : { kind: kind.value } })
  }
}
</script>

<template>
  <FormPage title="Bulk change" :subtitle="kind.title" :load="load" :save="save" :is-changed="isChanged" :is-busy="isRunning" save-label="Change">
    <p v-if="isRunning" class="message" role="status">A bulk change is running. Another one can start when it has ended.</p>
    <section v-if="detail" class="card">
      <dl class="facts">
        <dt>{{ kind.column }}</dt>
        <dd><CertificateInfo v-if="detail.value.certificate" :certificate="detail.value.certificate" /><template v-else>{{ detail.value.name }}</template></dd>
        <dt>Used by</dt>
        <dd>{{ plural(detail.value.serviceGroupCount, 'service group') }}<template v-if="detail.value.endpointCount !== null">, {{ plural(detail.value.endpointCount, 'endpoint') }}</template></dd>
      </dl>
      <FieldRow v-if="!isOwner && kind.value !== 'certificate'" v-slot="{ field }" label="Service group" help="Access Points are changed only together with all service groups.">
        <select v-bind="field" v-model="model.serviceGroupId">
          <option value="">all</option>
          <option v-for="id in detail.serviceGroupIds" :key="id" :value="id">{{ id }}</option>
        </select>
      </FieldRow>
      <template v-if="kind.value === 'servicevalidity'">
        <FieldRow v-slot="{ field }" label="Valid from">
          <select v-bind="field" v-model="model.changeFrom"><option v-for="a in actions" :key="a.value" :value="a.value">{{ a.title }}</option></select>
          <input v-if="model.changeFrom === 'set'" v-model="model.from" type="date" class="short" aria-label="New start" />
        </FieldRow>
        <FieldRow v-slot="{ field }" label="Valid to" help="They end at the start of this day.">
          <select v-bind="field" v-model="model.changeTo"><option v-for="a in actions" :key="a.value" :value="a.value">{{ a.title }}</option></select>
          <input v-if="model.changeTo === 'set'" v-model="model.to" type="date" class="short" aria-label="New end" />
        </FieldRow>
      </template>
      <FieldRow v-else-if="kind.value === 'certificate'" v-slot="{ field }" label="New certificate" required help="In PEM format. It is changed in all endpoints and Access Points.">
        <textarea v-bind="field" v-model="model.value" class="code" rows="8" spellcheck="false" placeholder="-----BEGIN CERTIFICATE-----" />
      </FieldRow>
      <FieldRow v-else-if="isOwner" v-slot="{ field }" label="New owner" required>
        <select v-bind="field" v-model="model.value"><option v-for="o in owners.filter((x) => x.id !== detail!.text)" :key="o.id" :value="o.id">{{ o.userName }}</option></select>
      </FieldRow>
      <FieldRow v-else v-slot="{ field }" :label="'New ' + (kind.value === 'url' ? 'URL' : 'technical contact')" required>
        <input v-bind="field" v-model="model.value" type="text" spellcheck="false" />
      </FieldRow>
    </section>
    <section v-if="detail && isOwner" class="card" aria-labelledby="groups-title">
      <div class="card-header"><h2 id="groups-title">Service groups</h2></div>
      <div class="filters">
        <input v-model="search" type="search" class="search-field" aria-label="Search by participant ID" placeholder="Search by participant ID" />
        <label class="check"><input v-model="isAll" type="checkbox" /> All {{ detail.serviceGroupIds.length }}</label>
        <span class="check" role="status">{{ model.selected.length }} selected</span>
      </div>
      <ul class="checks">
        <li v-for="id in found.slice(0, maxShown)" :key="id"><label class="check"><input v-model="model.selected" type="checkbox" :value="id" /> {{ id }}</label></li>
      </ul>
      <p v-if="found.length > maxShown" class="empty">And {{ found.length - maxShown }} more; search for them.</p>
    </section>
  </FormPage>
</template>
