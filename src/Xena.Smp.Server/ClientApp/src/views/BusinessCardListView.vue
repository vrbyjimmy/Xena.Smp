<script setup lang="ts">
import { onMounted, ref, useTemplateRef } from 'vue'
import { call, type BusinessCardSummary, type FormOptions } from '../api'
import { application } from '../application'
import ListPage from '../components/ListPage.vue'
import { reloadAfterLogin } from '../form'
import { businessCardLink, serviceGroupLink } from '../links'
import { loadFormOptions } from '../options'
import { ask, attempt, notify } from '../ui'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const options = ref<FormOptions>()
const isSending = ref(false)
const loadOptions = () => attempt(async () => (options.value = await loadFormOptions()))
onMounted(loadOptions)
reloadAfterLogin(() => options.value === undefined, loadOptions)

async function send(id: string) {
  isSending.value = true
  if (await attempt(() => call('POST', '/business-card/push', { serviceGroupId: id }))) {
    notify(`The business card was sent to the ${application.directoryName}.`)
  }

  isSending.value = false
}

async function sendAll() {
  if (
    (await ask({ title: 'Send all business cards?', text: `All business cards are sent to the ${application.directoryName} in the background. This may take a while.`, action: 'Send all' })) &&
    (await attempt(() => call('POST', '/business-cards/push')))
  ) {
    notify(`The business cards are being sent to the ${application.directoryName} in the background.`)
  }
}

async function remove(c: BusinessCardSummary) {
  if (
    (await ask({ title: 'Delete the business card?', text: `${c.serviceGroupId}\n${c.entities[0]?.name ?? ''}`, action: 'Delete', isDangerous: true })) &&
    (await attempt(() => call('DELETE', '/business-card', { serviceGroupId: c.serviceGroupId })))
  ) {
    notify('The business card was deleted.')
    await list.value?.load()
  }
}
</script>

<template>
  <ListPage ref="list" title="Business cards" path="/business-cards" search-label="Search by service group or name" empty="There is no business card yet.">
    <template #commands>
      <button v-if="options?.directoryEnabled" type="button" @click="sendAll">Send all to the {{ application.directoryName }}</button>
      <RouterLink class="button primary" :to="{ name: 'new-business-card' }">New business card</RouterLink>
    </template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Business entities</th><th>Service group</th><th><span class="hidden">Commands</span></th></tr></thead>
        <tbody>
          <tr v-for="c in items" :key="c.serviceGroupId">
            <td data-label="Business entities">
              <RouterLink :to="businessCardLink(c.serviceGroupId)"><span v-for="(e, i) in c.entities" :key="i" class="line">{{ e.name || 'without a name' }} ({{ e.countryCode }})</span></RouterLink>
            </td>
            <td data-label="Service group"><RouterLink :to="serviceGroupLink(c.serviceGroupId)">{{ c.serviceGroupId }}</RouterLink></td>
            <td class="commands">
              <button v-if="options?.directoryEnabled" type="button" class="link" :disabled="isSending" @click="send(c.serviceGroupId)">Send to the Directory</button>
              <button type="button" class="link danger" @click="remove(c)">Delete</button>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
