<script setup lang="ts">
import { call, type ApiToken } from '../api'
import { formatTime } from '../text'
import { ask, attempt, notify } from '../ui'

defineProps<{ tokens: readonly ApiToken[]; showUser?: boolean }>()
const emit = defineEmits<{ changed: [] }>()
const stateOf = (t: ApiToken) => (t.isValid ? 'valid' : t.revoked ? 'revoked' : 'expired')

async function change(t: ApiToken, isDeletion: boolean) {
  const answer = await ask({
    title: isDeletion ? 'Delete the API token?' : 'Revoke the API token?',
    text: `${t.description ?? 'without a description'}\n\n${isDeletion ? 'It is not in the list any more, and does not work.' : 'It does not work any more, but stays in the list.'}`,
    action: isDeletion ? 'Delete' : 'Revoke',
    isDangerous: true,
  })
  const path = '/api-tokens/' + encodeURIComponent(t.id)
  if (answer && (await attempt(() => (isDeletion ? call('DELETE', path) : call('POST', path + '/revoke'))))) {
    notify(isDeletion ? 'The API token was deleted.' : 'The API token was revoked.')
    emit('changed')
  }
}
</script>

<template>
  <table class="list card">
    <thead>
      <tr><th>Description</th><th v-if="showUser">User</th><th>Created</th><th>Valid to</th><th>Last use</th><th>State</th><th><span class="hidden">Commands</span></th></tr>
    </thead>
    <tbody>
      <tr v-for="t in tokens" :key="t.id">
        <td data-label="Description">{{ t.description ?? '–' }}</td>
        <td v-if="showUser" data-label="User"><RouterLink :to="{ name: 'user', query: { id: t.userId } }">{{ t.userName ?? 'deleted user' }}</RouterLink></td>
        <td data-label="Created">{{ formatTime(t.creationDateTime) || '–' }}</td>
        <td data-label="Valid to">{{ formatTime(t.expirationDateTime) || 'unlimited' }}</td>
        <td data-label="Last use">{{ formatTime(t.lastUsedDateTime) || 'never' }}</td>
        <td data-label="State"><span class="badge" :class="t.isValid ? 'success' : 'warning'">{{ stateOf(t) }}</span></td>
        <td class="commands">
          <button v-if="!t.revoked" type="button" class="link" @click="change(t, false)">Revoke</button>
          <button type="button" class="link danger" @click="change(t, true)">Delete</button>
        </td>
      </tr>
    </tbody>
  </table>
</template>
