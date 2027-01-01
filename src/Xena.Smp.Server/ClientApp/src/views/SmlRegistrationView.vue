<script setup lang="ts">
import { computed, ref, shallowRef } from 'vue'
import { call, get, type SmlRegistration } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { formatTime, plural } from '../text'
import { ask, attempt, notify } from '../ui'

const { model, isChanged, set } = useModel({ logicalAddress: '' })
const current = shallowRef<SmlRegistration>()
const isBusy = ref(false)
const registration = computed(() => current.value?.registration)
const isRegistered = computed(() => registration.value?.state === 'registered')

function show(r: SmlRegistration) {
  current.value = r
  set({ logicalAddress: r.registration?.logicalAddress ?? r.defaultLogicalAddress ?? '' })
}

const load = async () => show(await get<SmlRegistration>('/sml/registration'))

async function save() {
  const wasRegistered = isRegistered.value
  show(await call<SmlRegistration>(wasRegistered ? 'PUT' : 'POST', '/sml/registration', undefined, model.value))
  notify(wasRegistered ? 'The address in the SML was changed.' : 'This SMP was registered in the SML.')
}

async function checkAgain() {
  isBusy.value = true
  await attempt(load)
  isBusy.value = false
}

async function unregister() {
  isBusy.value = true
  await attempt(async () => {
    const { count, hasMore } = await get<{ count: number; hasMore: boolean }>('/sml/participant-count')
    const participants = hasMore ? `more than ${count} participants` : plural(count, 'participant')
    if (
      await ask({
        title: 'Remove this SMP from the SML?',
        text: `The SML deletes the SMP "${current.value!.smpId}" with ${participants}. Nobody finds them any more. Registering the SMP again does not bring them back; the SML comparison can register them one after the other.`,
        action: 'Remove it',
        isDangerous: true,
      })
    ) {
      show(await call<SmlRegistration>('DELETE', '/sml/registration'))
      notify('This SMP was removed from the SML.')
    }
  })
  isBusy.value = false
}
</script>

<template>
  <FormPage
    title="SML registration" :subtitle="current?.smlName ?? null" :load="load" :save="save" :is-changed="isChanged" :is-read-only="!registration || registration.state === 'checkFailed'"
    :is-busy="isBusy" :save-label="isRegistered ? 'Change the address' : 'Register'">
    <template #commands><button v-if="isRegistered" type="button" class="danger" :disabled="isBusy" @click="unregister">{{ isBusy ? 'Please wait…' : 'Remove from the SML' }}</button><button v-if="registration?.state === 'checkFailed'" type="button" :disabled="isBusy" @click="checkAgain">Ask the SML again</button></template>
    <div v-if="current && !current.smlEnabled" class="message warning"><p>The SML is not used. <RouterLink :to="{ name: 'settings' }">Turn it on in the settings</RouterLink> first.</p></div>
    <p v-else-if="current && !registration" class="message warning">No SML is selected in the settings, or the ID of this SMP is missing in the configuration (Smp:Sml:SmpId).</p>
    <p v-else-if="registration?.state === 'checkFailed'" class="message error">The SML did not say whether it knows this SMP: {{ registration.error }}</p>
    <section v-if="current" class="card">
      <dl class="facts">
        <dt>SML</dt><dd>{{ current.smlName ?? 'none' }}</dd>
        <dt>ID of this SMP</dt><dd>{{ current.smpId ?? 'not configured' }}</dd>
        <template v-if="registration && registration.state !== 'checkFailed'">
          <dt>State</dt>
          <dd><span class="badge" :class="isRegistered ? 'success' : 'warning'">{{ isRegistered ? 'registered' : 'not registered' }}</span> {{ formatTime(registration.checkedAt) }}</dd>
          <template v-if="isRegistered"><dt>Address in the SML</dt><dd>{{ registration.logicalAddress }}</dd></template>
        </template>
      </dl>
      <FieldRow v-if="registration && registration.state !== 'checkFailed'" v-slot="{ field }" label="Address" name="logicalAddress" required help="The public URL of this SMP, to which the SML leads everybody.">
        <input v-bind="field" v-model="model.logicalAddress" type="url" placeholder="https://smp.example.org" />
      </FieldRow>
    </section>
  </FormPage>
</template>
