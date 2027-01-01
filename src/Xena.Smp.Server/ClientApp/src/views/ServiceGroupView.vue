<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, download, get, getAll, type CustomProperty, type FormOptions, type IdentifierInput, type Owner, type ServiceGroup } from '../api'
import DnsResult from '../components/DnsResult.vue'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import IdentifierFields from '../components/IdentifierFields.vue'
import RedirectTable from '../components/RedirectTable.vue'
import ServiceInformationCard from '../components/ServiceInformationCard.vue'
import { useDnsCheck } from '../dns'
import { useModel } from '../form'
import { businessCardLink, publicUrl, serviceGroupLink } from '../links'
import { loadFormOptions } from '../options'
import { session } from '../session'
import { formatTime, orNull, plural } from '../text'
import { ask, attempt, notify } from '../ui'

interface Model {
  participant: IdentifierInput
  ownerId: string
  extension: string | null
  customProperties: CustomProperty[]
  createInSml: boolean
}

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-service-group'
// of a new one: the one to copy
const id = String(route.query.id ?? '')
const { model, isChanged, set } = useModel<Model>({ participant: { scheme: null, value: '' }, ownerId: '', extension: null, customProperties: [], createInSml: false })
const options = ref<FormOptions>()
const owners = ref<Owner[]>([])
const current = shallowRef<ServiceGroup>()
const { results, isChecking, check } = useDnsCheck()

function show(group: ServiceGroup) {
  current.value = group
  set({ participant: { ...group.participant }, ownerId: group.ownerId, extension: group.extension, customProperties: group.customProperties.map((p) => ({ ...p })), createInSml: false })
}

async function load() {
  const [formOptions, allOwners, group] = await Promise.all([loadFormOptions(), getAll<Owner>('/owners'), id === '' ? null : get<ServiceGroup>('/service-group', { id })])
  options.value = formOptions
  owners.value = allOwners
  if (isNew && group) {
    // a copy: with the same endpoints it would be another participant at the same Access Point, so they are not copied
    set({ participant: { ...group.participant }, ownerId: group.ownerId, extension: group.extension, customProperties: group.customProperties.map((p) => ({ ...p })), createInSml: formOptions.smlEnabled })
  } else if (group) {
    show(group)
  } else {
    set({
      participant: { scheme: formOptions.participant.default, value: '' },
      ownerId: session.user?.id ?? '',
      extension: null,
      customProperties: [],
      createInSml: formOptions.smlEnabled,
    })
  }
}

async function save() {
  const values = { ownerId: model.value.ownerId, extension: orNull(model.value.extension), customProperties: model.value.customProperties }
  if (isNew) {
    const group = await call<ServiceGroup>('POST', '/service-groups', undefined, { participant: model.value.participant, createInSml: model.value.createInSml, ...values })
    notify('The service group was created.')
    return () => router.replace(serviceGroupLink(group.participant.id))
  }

  show(await call<ServiceGroup>('PUT', '/service-group', { id }, { version: current.value!.version, ...values }))
  notify('The service group was saved.')
}

/** Reads what is below the form again; what was entered in the form stays. */
async function loadBelow() {
  await attempt(async () => {
    const group = await get<ServiceGroup>('/service-group', { id })
    current.value = { ...group, version: current.value!.version }
  })
}

async function remove() {
  const group = current.value!
  const endpoints = group.serviceInformation.reduce((sum, i) => sum + i.processes.reduce((s, p) => s + p.endpoints.length, 0), 0)
  const answer = await ask({
    title: 'Delete the service group?',
    text: `${id}\n\nEverything of it will be deleted too: ${plural(endpoints, 'endpoint')}, ${plural(group.redirects.length, 'redirect')}${group.hasBusinessCard ? ' and the business card' : ''}.`,
    action: 'Delete',
    isDangerous: true,
    ...(options.value?.smlEnabled ? { option: 'Delete the participant in the SML too', optionValue: true } : {}),
  })
  if (answer && (await attempt(() => call('DELETE', '/service-group', { id, deleteInSml: answer.option })))) {
    notify('The service group was deleted.')
    set(model.value)
    await router.replace({ name: 'service-groups' })
  }
}

function ruleOf(name: string) {
  const predefined = options.value?.predefinedCustomProperties.find((p) => p.name === name.trim())
  return predefined ? `${predefined.displayName}: ${predefined.valueRule}` : undefined
}
</script>

<template>
  <FormPage :title="isNew ? 'New service group' : 'Service group'" :subtitle="isNew ? null : id" :load="load" :save="save" :is-changed="isChanged">
    <template #commands>
      <template v-if="!isNew">
        <a class="button" :href="publicUrl(id)" target="_blank" rel="noopener">Public data</a>
        <button v-if="options?.smlEnabled" type="button" :disabled="isChecking" @click="check([id])">Check the DNS</button>
        <button v-if="session.user?.isAdministrator || current?.ownerId === session.user?.id" type="button" @click="attempt(() => download('/export/service-group', { id, 'include-business-cards': true }))">Export</button>
        <RouterLink class="button" :to="{ name: 'new-service-group', query: { id } }">Copy</RouterLink>
        <button type="button" class="danger" @click="remove">Delete</button>
      </template>
    </template>
    <p v-if="results.has(id)" class="message"><DnsResult changeable :check="results.get(id)" /></p>
    <section class="card">
      <IdentifierFields v-if="isNew && options" v-model="model.participant" label="Participant ID" name="participant" :options="options.participant" placeholder="9915:test" />
      <FieldRow v-slot="{ field }" label="Owner" name="ownerId" required help="The owner can change the service group by the REST API.">
        <select v-bind="field" v-model="model.ownerId">
          <option v-if="!owners.some((o) => o.id === model.ownerId)" :value="model.ownerId">{{ current?.ownerName ?? (model.ownerId ? 'deleted user' : '') }}</option>
          <option v-for="o in owners" :key="o.id" :value="o.id">{{ o.userName }}</option>
        </select>
      </FieldRow>
      <FieldRow v-if="isNew && options?.smlEnabled" v-slot="{ field }" label="SML" name="createInSml">
        <label class="check"><input v-bind="field" v-model="model.createInSml" type="checkbox" /> Register the participant in the SML</label>
      </FieldRow>
      <FieldRow label="Custom properties" name="customProperties" group>
        <template #default="{ field }">
          <div v-bind="field" class="rows">
            <div v-for="(p, i) in model.customProperties" :key="i" class="row">
              <FieldRow v-slot="{ field: f }" label="Name" :name="`customProperties[${i}].name`"><input v-bind="f" v-model="p.name" type="text" list="predefined-properties" spellcheck="false" autocapitalize="off" /></FieldRow>
              <FieldRow label="Value" :name="`customProperties[${i}].value`" :help="ruleOf(p.name)">
                <template #default="{ field: f }"><input v-bind="f" v-model="p.value" type="text" /></template>
              </FieldRow>
              <FieldRow v-slot="{ field: f }" label="Visible">
                <select v-bind="f" v-model="p.type"><option value="public">to everybody</option><option value="private">only here</option></select>
              </FieldRow>
              <button type="button" class="link danger" :aria-label="`Remove the custom property ${p.name}`" @click="model.customProperties.splice(i, 1)">Remove</button>
            </div>
            <button type="button" @click="model.customProperties.push({ type: 'public', name: '', value: '' })">Add a custom property</button>
            <datalist id="predefined-properties"><option v-for="p in options?.predefinedCustomProperties" :key="p.name" :value="p.name">{{ p.displayName }}</option></datalist>
          </div>
        </template>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Extension" name="extension" help="XML, or a JSON list of extensions. Usually empty.">
        <textarea v-bind="field" v-model="model.extension" class="code" rows="3" spellcheck="false" />
      </FieldRow>
      <FieldRow v-if="current?.lastModified" label="Last change" group><p class="text">{{ formatTime(current.lastModified) }}</p></FieldRow>
    </section>
    <template #below>
      <template v-if="current">
        <div class="section-header">
          <h2>Endpoints</h2>
          <RouterLink class="button" :to="{ name: 'new-endpoint', query: { serviceGroupId: id } }">New endpoint</RouterLink>
        </div>
        <p v-if="current.serviceInformation.length === 0" class="empty">There is no endpoint yet.</p>
        <ServiceInformationCard v-for="s in current.serviceInformation" :key="s.documentType.id" :information="s" @deleted="loadBelow" />
        <div class="section-header">
          <h2>Redirects</h2>
          <RouterLink class="button" :to="{ name: 'new-redirect', query: { serviceGroupId: id } }">New redirect</RouterLink>
        </div>
        <p v-if="current.redirects.length === 0" class="empty">There is no redirect to another SMP.</p>
        <RedirectTable v-else :redirects="current.redirects" @deleted="loadBelow" />
        <div class="section-header">
          <h2>Business card</h2>
          <RouterLink v-if="current.hasBusinessCard" class="button" :to="businessCardLink(id)">Open the business card</RouterLink>
          <RouterLink v-else class="button" :to="{ name: 'new-business-card', query: { serviceGroupId: id } }">New business card</RouterLink>
        </div>
      </template>
    </template>
  </FormPage>
</template>
