<script setup lang="ts">
import { computed, onMounted, ref, shallowRef } from 'vue'
import { get, type ImportLevel, type ImportReport } from '../api'
import { reloadAfterLogin } from '../form'
import { formatTime, plural } from '../text'
import { messageOf } from '../ui'

// What an import did, or the check of its file.
const props = defineProps<{ jobId: string }>()
// more would only slow the browser down
const maxShown = 500
const report = shallowRef<ImportReport>()
const error = ref<string>()
const onlyProblems = ref(false)
const problems = computed(() => report.value?.actions.filter((a) => a.level === 'warning' || a.level === 'error') ?? [])
const shown = computed(() => (onlyProblems.value ? problems.value : (report.value?.actions ?? [])))
const classes: Record<ImportLevel, string> = { info: '', warning: 'warning', error: 'error' }

async function load() {
  error.value = undefined
  try {
    report.value = await get<ImportReport>('/import/' + encodeURIComponent(props.jobId))
    onlyProblems.value = problems.value.length > 0
  } catch (e) {
    error.value = messageOf(e)
  }
}

onMounted(load)
reloadAfterLogin(() => error.value !== undefined, load)
</script>

<template>
  <div v-if="error" class="message error" role="alert"><p>{{ error }}</p><button type="button" @click="load">Try again</button></div>
  <section v-if="report" class="card" aria-labelledby="report-title">
    <div class="card-header">
      <h2 id="report-title">{{ report.settings.dryRun ? 'Result of the check' : 'Result of the import' }}</h2>
      <label class="check"><input v-model="onlyProblems" type="checkbox" /> Only warnings and errors ({{ problems.length }})</label>
    </div>
    <p v-if="shown.length === 0" class="empty">None.</p>
    <table v-else class="list">
      <thead><tr><th>Time</th><th>Level</th><th>Participant</th><th>Message</th></tr></thead>
      <tbody>
        <tr v-for="(a, i) in shown.slice(0, maxShown)" :key="i">
          <td data-label="Time">{{ formatTime(a.datetime) }}</td>
          <td data-label="Level"><span class="badge" :class="classes[a.level]">{{ a.level }}</span></td>
          <td data-label="Participant">{{ a.participantID ?? '–' }}</td>
          <td data-label="Message">{{ a.message }}</td>
        </tr>
      </tbody>
    </table>
    <p v-if="shown.length > maxShown" class="empty">And {{ plural(shown.length - maxShown, 'more line') }}.</p>
  </section>
</template>
