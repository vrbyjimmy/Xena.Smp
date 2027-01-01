<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { call, get, type FailedMail, type MailState } from '../api'
import RecordPage from '../components/RecordPage.vue'
import { formatTime } from '../text'
import { ask, attempt, notify } from '../ui'

const state = shallowRef<MailState>()
const isSending = ref(false)
const load = async () => (state.value = await get<MailState>('/mails'))

async function send(path: string, text: string) {
  isSending.value = true
  if (await attempt(() => call('POST', path))) {
    notify(text)
  }

  await attempt(load)
  isSending.value = false
}

async function forget(m: FailedMail) {
  if ((await ask({ title: 'Delete the e-mail?', text: m.subject, action: 'Delete', isDangerous: true })) && (await attempt(() => call('DELETE', '/mails/' + encodeURIComponent(m.id))))) {
    await attempt(load)
  }
}
</script>

<template>
  <RecordPage title="E-mails" :subtitle="state ? `of the server ${state.node}` : ''" :load="load">
    <template #commands><button v-if="state?.isConfigured" type="button" :disabled="isSending" @click="send('/mails/test', 'The test e-mail was sent.')">Send a test e-mail</button></template>
    <template v-if="state">
      <p v-if="state.isConfigured">The errors in the log are sent to {{ state.to }} from {{ state.from }} by {{ state.host }}, those of the same place once an hour.</p>
      <p v-else class="message">No e-mails are sent: Smp:Mail:Host, From and To are not configured.</p>
      <div class="section-header"><h2>E-mails that could not be sent</h2></div>
      <p v-if="state.failed.length === 0" class="empty">There is none.</p>
      <section v-for="m in state.failed" :key="m.id" class="card" :aria-label="m.subject">
        <h3>{{ m.subject }}</h3>
        <p>{{ formatTime(m.time) }}: {{ m.error }}</p>
        <details><summary>Text</summary><pre>{{ m.body }}</pre></details>
        <div class="commands">
          <button type="button" :disabled="isSending" @click="send(`/mails/${encodeURIComponent(m.id)}/send`, 'The e-mail was sent.')">Try again</button>
          <button type="button" class="danger" :disabled="isSending" @click="forget(m)">Delete</button>
        </div>
      </section>
    </template>
  </RecordPage>
</template>
