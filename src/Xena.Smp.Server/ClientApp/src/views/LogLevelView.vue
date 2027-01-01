<script setup lang="ts">
import { ref } from 'vue'
import { call, get, type LogLevel, type LogLevelRule } from '../api'
import FieldRow from '../components/FieldRow.vue'
import RecordPage from '../components/RecordPage.vue'
import { provideFormErrors } from '../form'
import { attempt, notify } from '../ui'

const levels: LogLevel[] = ['trace', 'debug', 'information', 'warning', 'error', 'critical', 'none']
const rules = ref<LogLevelRule[]>([])
const category = ref('')
const level = ref<LogLevel>('debug')
const { clear, show, general } = provideFormErrors()
const load = async () => (rules.value = await get<LogLevelRule[]>('/log-levels'))

async function set(name: string, newLevel: LogLevel | null) {
  rules.value = await call<LogLevelRule[]>('PUT', '/log-levels', undefined, { category: name, level: newLevel })
  notify(newLevel ? 'The level was set. The other servers follow within a minute.' : 'The level of the configuration counts again.')
}

async function add() {
  clear()
  try {
    await set(category.value, level.value)
    category.value = ''
  } catch (e) {
    show(e)
  }
}
</script>

<template>
  <RecordPage title="Log levels" :load="load">
    <p>A level counts at once and until it is removed here, also after a restart. Trace and debug can write much, and what they write may be personal: remove them when you have seen enough.</p>
    <table class="list card">
      <thead><tr><th>Loggers</th><th>Level</th><th>Configured</th><th></th></tr></thead>
      <tbody>
        <tr v-for="r in rules" :key="`${r.category} ${r.provider}`">
          <td data-label="Loggers">{{ r.category || 'all others' }}<template v-if="r.provider"> (only {{ r.provider }})</template></td>
          <td data-label="Level">{{ r.level }} <span v-if="r.isSet" class="badge">set here</span></td>
          <td data-label="Configured">{{ r.configured ?? '–' }}</td>
          <td><button v-if="r.isSet" type="button" class="link danger" @click="attempt(() => set(r.category, null))">Remove</button></td>
        </tr>
      </tbody>
    </table>
    <form class="card" aria-labelledby="set-title" @submit.prevent="add">
      <h2 id="set-title">Set a level</h2>
      <p v-for="(e, i) in general" :key="i" class="message error" role="alert">{{ e.message }}</p>
      <FieldRow v-slot="{ field }" label="Loggers" name="category" help="The start of their names, e.g. Xena.Smp.Server.Sml or Microsoft.EntityFrameworkCore. Empty = all others."><input v-bind="field" v-model.trim="category" maxlength="255" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Level" name="level"><select v-bind="field" v-model="level" class="short"><option v-for="l in levels" :key="l" :value="l">{{ l }}</option></select></FieldRow>
      <div class="commands"><button type="submit" class="primary">Set the level</button></div>
    </form>
  </RecordPage>
</template>
