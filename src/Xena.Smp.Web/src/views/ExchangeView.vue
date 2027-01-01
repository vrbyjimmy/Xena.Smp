<script setup lang="ts">
import { computed, onMounted, ref, shallowRef } from 'vue'
import { call, download, getAll, type ImportLevel, type ImportReport, type Owner } from '../api'
import FieldRow from '../components/FieldRow.vue'
import PageHeader from '../components/PageHeader.vue'
import { loadFormOptions } from '../options'
import { session } from '../session'
import { formatTime, plural } from '../text'
import { ask, attempt, notify } from '../ui'

// more would only slow the browser down
const maxShown = 500
const isAdministrator = computed(() => session.user?.isAdministrator ?? false)
const what = ref('own')
const withBusinessCards = ref(true)
const owners = ref<Owner[]>([])
const ownerId = ref(session.user?.id ?? '')
const file = shallowRef<File>()
const defaultOwnerId = ref(session.user?.id ?? '')
const isOverwriting = ref(false)
const isBusy = ref(false)
const report = shallowRef<ImportReport>()
const onlyProblems = ref(false)
const problems = computed(() => report.value?.actions.filter((a) => a.level === 'warning' || a.level === 'error') ?? [])
const shown = computed(() => (onlyProblems.value ? problems.value : (report.value?.actions ?? [])))
const classes: Record<ImportLevel, string> = { info: '', success: 'success', warning: 'warning', error: 'error' }

onMounted(() =>
  attempt(async () => {
    withBusinessCards.value = (await loadFormOptions()).directoryEnabled
    owners.value = await getAll<Owner>('/owners')
  }),
)

async function run(work: () => Promise<unknown>): Promise<boolean> {
  isBusy.value = true
  try {
    return await attempt(work)
  } finally {
    isBusy.value = false
  }
}

const exportFile = () =>
  run(() => download('/export/' + what.value, { 'include-business-cards': withBusinessCards.value, ownerId: what.value === 'owner' ? ownerId.value : undefined }))

async function importFile(isDryRun: boolean) {
  if (!file.value) {
    notify('Choose the file first.', true)
    return
  }

  const text = isOverwriting.value
    ? 'Service groups and business cards of the file replace those that are here. The SML is not changed.'
    : 'Service groups and business cards that are here already stay as they are.'
  if (!isDryRun && !(await ask({ title: 'Import the file?', text: `${file.value.name}\n\n${text}`, action: 'Import', isDangerous: isOverwriting.value }))) {
    return
  }

  report.value = undefined
  if (
    await run(async () => {
      report.value = await call<ImportReport>('POST', '/import', { ownerId: defaultOwnerId.value, 'overwrite-existing': isOverwriting.value, 'dry-run': isDryRun }, file.value)
      onlyProblems.value = problems.value.length > 0
    })
  ) {
    notify(isDryRun ? 'The file was checked. Nothing was changed.' : 'The import has ended.')
  }
}
</script>

<template>
  <PageHeader title="Export and import" />
  <form class="card" aria-labelledby="export-title" @submit.prevent="exportFile">
    <div class="card-header"><h2 id="export-title">Export</h2><button type="submit" class="primary" :disabled="isBusy">Download the file</button></div>
    <FieldRow v-slot="{ field }" label="Service groups">
      <select v-bind="field" v-model="what">
        <option value="own">my own</option>
        <template v-if="isAdministrator">
          <option value="all">all</option>
          <option value="owner">of an owner</option>
          <option value="outbound-migrations">that are being given to another SMP</option>
        </template>
      </select>
    </FieldRow>
    <FieldRow v-if="what === 'owner'" v-slot="{ field }" label="Owner">
      <select v-bind="field" v-model="ownerId"><option v-for="o in owners" :key="o.id" :value="o.id">{{ o.userName }}</option></select>
    </FieldRow>
    <FieldRow v-slot="{ field }" label="Business cards"><label class="check"><input v-bind="field" v-model="withBusinessCards" type="checkbox" /> Include the business cards</label></FieldRow>
  </form>
  <form v-if="isAdministrator" class="card" aria-labelledby="import-title" @submit.prevent="importFile(false)">
    <div class="card-header">
      <h2 id="import-title">Import</h2>
      <div class="commands">
        <button type="button" :disabled="isBusy" @click="importFile(true)">Only check the file</button>
        <button type="submit" class="primary" :disabled="isBusy">{{ isBusy ? 'Please wait…' : 'Import' }}</button>
      </div>
    </div>
    <FieldRow v-slot="{ field }" label="File" required help="An export of this server or of phoss-SMP (XML).">
      <input v-bind="field" type="file" accept=".xml,application/xml,text/xml" @change="file = ($event.target as HTMLInputElement).files?.[0]" />
    </FieldRow>
    <FieldRow v-slot="{ field }" label="Owner" help="Of the service groups whose owner in the file does not exist here.">
      <select v-bind="field" v-model="defaultOwnerId"><option v-for="o in owners" :key="o.id" :value="o.id">{{ o.userName }}</option></select>
    </FieldRow>
    <FieldRow v-slot="{ field }" label="Existing ones"><label class="check"><input v-bind="field" v-model="isOverwriting" type="checkbox" /> Replace what is here already</label></FieldRow>
  </form>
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
          <td data-label="Time">{{ formatTime(a.datetime + 'Z') }}</td>
          <td data-label="Level"><span class="badge" :class="classes[a.level]">{{ a.level }}</span></td>
          <td data-label="Participant">{{ a.participantID ?? '–' }}</td>
          <td data-label="Message">{{ a.message }}</td>
        </tr>
      </tbody>
    </table>
    <p v-if="shown.length > maxShown" class="empty">And {{ plural(shown.length - maxShown, 'more line') }}.</p>
  </section>
</template>
