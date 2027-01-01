<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { call, type HttpToolAnswer, type HttpToolKind } from '../api'
import { application } from '../application'
import { provideFormErrors } from '../form'
import FieldRow from './FieldRow.vue'

const url = ref('')
const kind = ref<HttpToolKind>('sml')
const answer = shallowRef<HttpToolAnswer>()
const isRunning = ref(false)
const { clear, show, general } = provideFormErrors()

async function run() {
  clear()
  answer.value = undefined
  isRunning.value = true
  try {
    answer.value = await call<HttpToolAnswer>('POST', '/tools/http', undefined, { url: url.value, as: kind.value })
  } catch (e) {
    show(e)
  } finally {
    isRunning.value = false
  }
}
</script>

<template>
  <form class="card" aria-labelledby="http-title" novalidate @submit.prevent="run">
    <h2 id="http-title">Call an address</h2>
    <p v-for="(e, i) in general" :key="i" class="message error" role="alert">{{ e.message }}</p>
    <FieldRow v-slot="{ field }" label="URL" name="url" required help="The server reads it by GET."><input v-bind="field" v-model="url" type="url" /></FieldRow>
    <FieldRow v-slot="{ field }" label="As it calls" name="as" help="They differ in the certificate of the server, the trusted authorities and the time limits.">
      <select v-bind="field" v-model="kind"><option value="sml">the SML</option><option value="directory">the {{ application.directoryName }}</option><option value="otherSmp">other SMPs</option></select>
    </FieldRow>
    <div class="commands"><button type="submit" :disabled="isRunning">{{ isRunning ? 'Calling…' : 'Call it' }}</button></div>
    <div v-if="answer" role="status">
      <p v-if="answer.error" class="message error">{{ answer.node }} got no answer in {{ answer.milliseconds }} ms: {{ answer.error }}</p>
      <template v-else>
        <p class="message">{{ answer.node }} got HTTP {{ answer.httpVersion }} status {{ answer.status }} in {{ answer.milliseconds }} ms.</p>
        <pre>{{ answer.headers.map((h) => `${h.name}: ${h.value}`).join('\n') }}</pre>
        <pre v-if="answer.body">{{ '\n' + answer.body }}</pre>
        <p v-if="answer.isCut"><em>The answer is longer.</em></p>
      </template>
    </div>
  </form>
</template>
