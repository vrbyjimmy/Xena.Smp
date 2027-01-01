<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type BusinessCard, type BusinessEntity, type FormOptions } from '../api'
import { application } from '../application'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import ServiceGroupField from '../components/ServiceGroupField.vue'
import { useModel } from '../form'
import { businessCardLink, serviceGroupLink } from '../links'
import { loadFormOptions } from '../options'
import { orNull } from '../text'
import { ask, attempt, notify } from '../ui'

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-business-card'
const id = String(route.query.serviceGroupId ?? '')
const { model, isChanged, set } = useModel<{ serviceGroupId: string; entities: BusinessEntity[] }>({ serviceGroupId: id, entities: [] })
const options = ref<FormOptions>()
const version = shallowRef('')
const isSending = ref(false)

const newEntity = (): BusinessEntity => ({
  id: null, names: [{ name: '', languageCode: null }], countryCode: '', geographicalInformation: null, identifiers: [], websiteUris: [], contacts: [], additionalInformation: null, registrationDate: null,
})

function show(card: BusinessCard) {
  version.value = card.version
  set({ serviceGroupId: card.serviceGroupId, entities: card.entities })
}

async function load() {
  options.value = await loadFormOptions()
  if (isNew) {
    const copied = route.query.copyOf ? await get<BusinessCard>('/business-card', { serviceGroupId: String(route.query.copyOf) }) : undefined
    set({ serviceGroupId: id, entities: copied?.entities.map((e) => ({ ...e, id: null })) ?? [newEntity()] })
  } else {
    show(await get<BusinessCard>('/business-card', { serviceGroupId: id }))
  }
}

async function save() {
  const entities = model.value.entities.map((e) => ({ ...e, registrationDate: orNull(e.registrationDate) }))
  if (isNew) {
    const card = await call<BusinessCard>('POST', '/business-cards', undefined, { serviceGroupId: model.value.serviceGroupId, entities })
    notify('The business card was created.')
    return () => router.replace(businessCardLink(card.serviceGroupId))
  }

  show(await call<BusinessCard>('PUT', '/business-card', { serviceGroupId: id }, { version: version.value, entities }))
  notify(options.value?.directoryEnabled && options.value.directoryAutoUpdate ? `The business card was saved. The ${application.directoryName} is told in the background.` : 'The business card was saved.')
}

async function send() {
  isSending.value = true
  if (await attempt(() => call('POST', '/business-card/push', { serviceGroupId: id }))) {
    notify(`The business card was sent to the ${application.directoryName}.`)
  }

  isSending.value = false
}

async function remove() {
  if (
    (await ask({ title: 'Delete the business card?', text: id, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', '/business-card', { serviceGroupId: id })))
  ) {
    notify('The business card was deleted.')
    set(model.value)
    await router.replace({ name: 'business-cards' })
  }
}
</script>

<template>
  <FormPage :title="isNew ? 'New business card' : 'Business card'" :subtitle="isNew ? null : id" :load="load" :save="save" :is-changed="isChanged">
    <template #commands>
      <template v-if="!isNew">
        <RouterLink class="button" :to="serviceGroupLink(id)">Service group</RouterLink>
        <button v-if="options?.directoryEnabled" type="button" :disabled="isSending || isChanged" @click="send">Send to the {{ application.directoryName }}</button>
        <RouterLink class="button" :to="{ name: 'new-business-card', query: { copyOf: id } }">Copy</RouterLink>
        <button type="button" class="danger" @click="remove">Delete</button>
      </template>
      <button type="button" @click="model.entities.push(newEntity())">Add a business entity</button>
    </template>
    <section v-if="isNew" class="card"><ServiceGroupField v-model="model.serviceGroupId" /></section>
    <section v-for="(e, i) in model.entities" :key="e.id ?? 'new' + i" class="card" :aria-label="`Business entity ${i + 1}`">
      <div class="card-header">
        <h2>{{ e.names[0]?.name || `Business entity ${i + 1}` }}</h2>
        <button v-if="model.entities.length > 1" type="button" class="link danger" @click="model.entities.splice(i, 1)">Remove the entity</button>
      </div>
      <FieldRow label="Names" :name="`entities[${i}].names`" group required>
        <template #default="{ field }">
          <div v-bind="field" class="rows">
            <div v-for="(n, j) in e.names" :key="j" class="row">
              <FieldRow v-slot="{ field: f }" label="Name" :name="`entities[${i}].names[${j}].name`" required><input v-bind="f" v-model="n.name" type="text" /></FieldRow>
              <FieldRow v-slot="{ field: f }" label="Language" :name="`entities[${i}].names[${j}].languageCode`"><input v-bind="f" v-model="n.languageCode" type="text" maxlength="2" class="tiny" placeholder="en" autocapitalize="off" /></FieldRow>
              <button v-if="e.names.length > 1" type="button" class="link danger" @click="e.names.splice(j, 1)">Remove</button>
            </div>
            <button type="button" @click="e.names.push({ name: '', languageCode: null })">Add a name in another language</button>
          </div>
        </template>
      </FieldRow>
      <FieldRow label="Country" :name="`entities[${i}].countryCode`" required help="Two letters, such as AT.">
        <template #default="{ field }"><input v-bind="field" v-model="e.countryCode" type="text" maxlength="2" class="tiny" /></template>
      </FieldRow>
      <FieldRow label="Geographical information" :name="`entities[${i}].geographicalInformation`" help="Such as the address.">
        <template #default="{ field }"><textarea v-bind="field" v-model="e.geographicalInformation" rows="2" /></template>
      </FieldRow>
      <FieldRow label="Identifiers" group>
        <template #default="{ field }">
          <div v-bind="field" class="rows">
            <div v-for="(n, j) in e.identifiers" :key="j" class="row">
              <FieldRow v-slot="{ field: f }" label="Scheme" :name="`entities[${i}].identifiers[${j}].scheme`" required><input v-bind="f" v-model="n.scheme" type="text" autocapitalize="off" /></FieldRow>
              <FieldRow v-slot="{ field: f }" label="Value" :name="`entities[${i}].identifiers[${j}].value`" required><input v-bind="f" v-model="n.value" type="text" /></FieldRow>
              <button type="button" class="link danger" @click="e.identifiers.splice(j, 1)">Remove</button>
            </div>
            <button type="button" @click="e.identifiers.push({ scheme: '', value: '' })">Add an identifier</button>
          </div>
        </template>
      </FieldRow>
      <FieldRow label="Web sites" group>
        <template #default="{ field }">
          <div v-bind="field" class="rows">
            <div v-for="(_, j) in e.websiteUris" :key="j" class="row">
              <FieldRow v-slot="{ field: f }" label="URL" :name="`entities[${i}].websiteUris[${j}]`" required><input v-bind="f" v-model="e.websiteUris[j]" type="url" placeholder="https://example.org" /></FieldRow>
              <button type="button" class="link danger" @click="e.websiteUris.splice(j, 1)">Remove</button>
            </div>
            <button type="button" @click="e.websiteUris.push('')">Add a web site</button>
          </div>
        </template>
      </FieldRow>
      <FieldRow label="Contacts" group>
        <template #default="{ field }">
          <div v-bind="field" class="rows">
            <div v-for="(c, j) in e.contacts" :key="j" class="row">
              <FieldRow v-slot="{ field: f }" label="Type"><input v-bind="f" v-model="c.type" type="text" /></FieldRow>
              <FieldRow v-slot="{ field: f }" label="Name"><input v-bind="f" v-model="c.name" type="text" /></FieldRow>
              <FieldRow v-slot="{ field: f }" label="Phone"><input v-bind="f" v-model="c.phoneNumber" type="tel" /></FieldRow>
              <FieldRow v-slot="{ field: f }" label="E-mail" :name="`entities[${i}].contacts[${j}].email`"><input v-bind="f" v-model="c.email" type="email" /></FieldRow>
              <button type="button" class="link danger" @click="e.contacts.splice(j, 1)">Remove</button>
            </div>
            <button type="button" @click="e.contacts.push({ type: null, name: null, phoneNumber: null, email: null })">Add a contact</button>
          </div>
        </template>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Additional information" :name="`entities[${i}].additionalInformation`"><textarea v-bind="field" v-model="e.additionalInformation" rows="2" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Registration date" :name="`entities[${i}].registrationDate`"><input v-bind="field" v-model="e.registrationDate" type="date" class="short" /></FieldRow>
    </section>
  </FormPage>
</template>
