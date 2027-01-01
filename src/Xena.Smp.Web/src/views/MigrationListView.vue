<script setup lang="ts">
import { computed, ref, useTemplateRef } from 'vue'
import { useRoute } from 'vue-router'
import { call, type FormOptions, type Migration } from '../api'
import DnsResult from '../components/DnsResult.vue'
import FilterSelect from '../components/FilterSelect.vue'
import ListPage from '../components/ListPage.vue'
import { useDnsCheck } from '../dns'
import { useExtra } from '../form'
import { serviceGroupLink } from '../links'
import { loadFormOptions } from '../options'
import { formatTime } from '../text'
import { ask, attempt, notify } from '../ui'

const route = useRoute()
const isInbound = computed(() => route.query.direction === 'inbound')
const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const options = ref<FormOptions>()
const isBusy = ref(false)
const { results, isChecking, check } = useDnsCheck()
const directions = [{ value: 'outbound', title: 'to other SMPs' }, { value: 'inbound', title: 'to this SMP' }]
const states = [{ value: '', title: 'all' }, { value: 'inProgress', title: 'in progress' }, { value: 'migrated', title: 'migrated' }, { value: 'cancelled', title: 'cancelled' }]
const stateTitle = (m: Migration) => states.find((s) => s.value === m.state)!.title
useExtra(async () => (options.value = await loadFormOptions()))

async function run(m: Migration, action: 'renew' | 'cancel' | 'finalize', title: string, text: string, label: string, done: string, isDangerous = false) {
  if (!(await ask({ title, text: `${m.participantId}\n\n${text}`, action: label, isDangerous }))) {
    return
  }

  isBusy.value = true
  if (await attempt(() => call('POST', `/migrations/${encodeURIComponent(m.id)}/${action}`))) {
    notify(done)
  }

  isBusy.value = false
  await list.value?.load()
}

const renew = (m: Migration) =>
  run(m, 'renew', 'Renew the migration key?', 'The SML gets a new key. The one of before does not work any more.', 'Renew', 'There is a new migration key.')
const cancel = (m: Migration) =>
  run(m, 'cancel', 'Cancel the migration?', 'The participant stays at this SMP, and the SML forgets the key.', 'Cancel the migration', 'The migration was cancelled.')
const finalize = (m: Migration) =>
  run(
    m, 'finalize', 'Finish the migration?', 'Do this only when the other SMP has taken the participant over. The service group is deleted here with its endpoints, redirects and business card. The SML is not changed.',
    'Delete it here', 'The migration is finished.', true)

async function remove(m: Migration) {
  const warning = m.state === 'inProgress' ? '\n\nThe SML still knows the key: the other SMP can take the participant over with it. Cancel the migration first to prevent that.' : ''
  if (
    (await ask({ title: 'Delete the record of the migration?', text: m.participantId + warning, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', '/migrations/' + encodeURIComponent(m.id))))
  ) {
    notify('The record was deleted.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage
    ref="list" title="Participant migrations" path="/migrations" search-label="Search by participant or key" :filters="{ direction: 'outbound', state: '' }" :kinds="['direction']"
    :empty="isInbound ? 'No participant was taken over yet.' : 'No participant was given to another SMP.'">
    <template #filters>
      <div class="filters">
        <FilterSelect label="Participants" name="direction" :options="directions" resets="state" />
        <FilterSelect v-if="!isInbound" label="State" name="state" :options="states" />
      </div>
    </template>
    <template #commands>
      <RouterLink class="button" :to="{ name: 'new-outbound-migration' }">Give a participant away</RouterLink>
      <RouterLink class="button primary" :to="{ name: 'new-inbound-migration' }">Take a participant over</RouterLink>
    </template>
    <template #above>
      <div v-if="options && !options.smlEnabled" class="message warning"><p>Participants can only be migrated while the SML is used. <RouterLink :to="{ name: 'settings' }">Turn it on in the settings</RouterLink> first.</p></div>
    </template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Participant</th><th>Start</th><th>Migration key</th><th>State</th><th><span class="hidden">Commands</span></th></tr></thead>
        <tbody>
          <tr v-for="m in items" :key="m.id">
            <td data-label="Participant">
              <RouterLink :to="serviceGroupLink(m.participantId)">{{ m.participantId }}</RouterLink>
              <DnsResult class="line" :check="results.get(m.participantId)" />
            </td>
            <td data-label="Start">{{ formatTime(m.initiationDateTime) }}</td>
            <td data-label="Migration key"><span class="code">{{ m.migrationKey }}</span></td>
            <td data-label="State"><span class="badge" :class="{ warning: m.state === 'inProgress', success: m.state === 'migrated' }">{{ stateTitle(m) }}</span></td>
            <td class="commands wrapping">
              <button type="button" class="link" :disabled="isChecking" @click="check([m.participantId])">Check the DNS</button>
              <template v-if="m.direction === 'outbound' && m.state === 'inProgress'">
                <template v-if="options?.smlEnabled">
                  <button type="button" class="link" :disabled="isBusy" @click="renew(m)">New key</button>
                  <button type="button" class="link" :disabled="isBusy" @click="cancel(m)">Cancel</button>
                </template>
                <button type="button" class="link" :disabled="isBusy" @click="finalize(m)">Finish</button>
              </template>
              <button type="button" class="link danger" @click="remove(m)">Delete the record</button>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
