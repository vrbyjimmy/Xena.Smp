<script setup lang="ts">
import { ref, shallowRef } from 'vue'
import { call, type PortToolAnswer } from '../api'
import { provideFormErrors } from '../form'
import FieldRow from './FieldRow.vue'

const host = ref('')
const ports = ref('443')
const answer = shallowRef<PortToolAnswer>()
const isRunning = ref(false)
const { clear, show, general } = provideFormErrors()

async function run() {
  clear()
  answer.value = undefined
  isRunning.value = true
  try {
    answer.value = await call<PortToolAnswer>('POST', '/tools/ports', undefined, { host: host.value, ports: ports.value })
  } catch (e) {
    show(e)
  } finally {
    isRunning.value = false
  }
}
</script>

<template>
  <form class="card" aria-labelledby="ports-title" novalidate @submit.prevent="run">
    <h2 id="ports-title">Try ports</h2>
    <p v-for="(e, i) in general" :key="i" class="message error" role="alert">{{ e.message }}</p>
    <FieldRow v-slot="{ field }" label="Host" name="host" required help="Its name or IP address. Without the proxy, if there is one."><input v-bind="field" v-model="host" /></FieldRow>
    <FieldRow v-slot="{ field }" label="Ports" name="ports" required help="With commas, at most 20."><input v-bind="field" v-model="ports" class="short" /></FieldRow>
    <div class="commands"><button type="submit" :disabled="isRunning">{{ isRunning ? 'Trying…' : 'Try them' }}</button></div>
    <div v-if="answer" role="status">
      <p>{{ answer.node }} found the addresses {{ answer.addresses.join(', ') }}.</p>
      <table class="list">
        <thead><tr><th>Port</th><th>State</th><th>Time</th></tr></thead>
        <tbody>
          <tr v-for="p in answer.ports" :key="p.port">
            <td data-label="Port">{{ p.port }}</td>
            <td data-label="State"><span class="badge" :class="p.isOpen ? 'success' : 'error'">{{ p.isOpen ? 'open' : 'closed' }}</span> {{ p.error }}</td>
            <td data-label="Time">{{ p.milliseconds }} ms</td>
          </tr>
        </tbody>
      </table>
    </div>
  </form>
</template>
