<script setup lang="ts">
import { ref } from 'vue'
import { call, type DnsCheck } from '../api'
import { describeDns } from '../dns'
import { ask, attempt, notify } from '../ui'

// What the DNS says about a participant; with `changeable` the participant of a service group of this SMP can be registered
// in the SML or removed from it, by what the DNS says.
const props = defineProps<{ check: DnsCheck | undefined; changeable?: boolean }>()
const isBusy = ref(false)

async function change(register: boolean) {
  const id = props.check!.serviceGroupId
  const answer = await ask(
    register
      ? { title: 'Register in the SML?', text: `${id}\n\nSenders then find this SMP by the DNS. The service group stays as it is.`, action: 'Register' }
      : { title: 'Remove from the SML?', text: `${id}\n\nSenders then do not find the participant any more, and another SMP can register it. The service group stays as it is.`, action: 'Remove', isDangerous: true },
  )
  if (!answer) {
    return
  }

  isBusy.value = true
  if (await attempt(() => call(register ? 'POST' : 'DELETE', '/service-group/sml', { id }))) {
    notify(`The participant was ${register ? 'registered in' : 'removed from'} the SML. The DNS can take an hour to show it.`)
  }

  isBusy.value = false
}
</script>

<template>
  <span v-if="check" role="status"><span class="badge" :class="check.state === 'resolved' ? 'success' : 'warning'">{{ check.state === 'resolved' ? 'found' : check.state === 'notRegistered' ? 'not found' : 'no answer' }}</span> {{ describeDns(check) }}
    <template v-if="changeable">{{ ' ' }}<button v-if="check.state === 'notRegistered'" type="button" class="link" :disabled="isBusy" @click="change(true)">Register in the SML</button>
      <button v-else-if="check.state === 'resolved'" type="button" class="link danger" :disabled="isBusy" @click="change(false)">Remove from the SML</button></template>
  </span>
</template>
