<script setup lang="ts">
import { computed, ref, shallowRef } from 'vue'
import { call, download, get, getAll, type FormOptions, type Job, type Owner, type StartedJob } from '../api'
import { application } from '../application'
import FieldRow from '../components/FieldRow.vue'
import ImportReportCard from '../components/ImportReportCard.vue'
import PageHeader from '../components/PageHeader.vue'
import { useExtra } from '../form'
import { loadFormOptions } from '../options'
import { useRunning } from '../running'
import { session } from '../session'
import { ask, attempt, notify } from '../ui'

const isAdministrator = computed(() => session.user?.isAdministrator ?? false)
const what = ref('own')
const withBusinessCards = ref(true)
const owners = ref<Owner[]>([])
const ownerId = ref(session.user?.id ?? '')
const file = shallowRef<File>()
const defaultOwnerId = ref(session.user?.id ?? '')
const isOverwriting = ref(false)
const isBusy = ref(false)
/** The import of this page; its report is shown when it has ended. */
let startedId: string | undefined
const reportId = ref<string>()
/** The export of this page, and its job when it has ended. */
let exportId: string | undefined
const exported = shallowRef<Job>()
const options = shallowRef<FormOptions>()
useExtra(async () => {
  options.value = await loadFormOptions()
  withBusinessCards.value = options.value.directoryEnabled
  owners.value = await getAll<Owner>('/owners')
})
const { isRunning, started: importStarted } = useRunning('import', () => {
  reportId.value = startedId
}, 2000, isAdministrator.value)
const { isRunning: isExporting, started: exportStarted } = useRunning('export', async () => {
  if (exportId) {
    await attempt(async () => (exported.value = await get<Job>('/jobs/' + exportId)))
  }
}, 2000, isAdministrator.value)

async function run(work: () => Promise<unknown>): Promise<boolean> {
  isBusy.value = true
  try {
    return await attempt(work)
  } finally {
    isBusy.value = false
  }
}

// the own ones at once, those of others in the background
const exportFile = () =>
  run(async () => {
    if (what.value === 'own') {
      await download('/export/own', { 'include-business-cards': withBusinessCards.value })
      return
    }

    exportId = exported.value = undefined
    exportId = (await call<StartedJob>('POST', '/exports', undefined, { what: what.value, ownerId: what.value === 'owner' ? ownerId.value : null, includeBusinessCards: withBusinessCards.value })).jobId
    await exportStarted()
  })

async function importFile(isDryRun: boolean) {
  if (!file.value) {
    notify('Choose the file first.', true)
    return
  }

  const text = [
    isOverwriting.value ? 'Service groups and business cards of the file replace those that are here.' : 'Service groups and business cards that are here already stay as they are.',
    options.value?.smlEnabled === false ? '' : 'Every new service group is registered in the SML.',
    options.value?.directoryEnabled === false ? '' : `The ${application.directoryName} is told of the business cards when the settings say so.`,
  ].filter(Boolean).join('\n\n')
  if (!isDryRun && !(await ask({ title: 'Import the file?', text: `${file.value.name}\n\n${text}`, action: 'Import', isDangerous: isOverwriting.value }))) {
    return
  }

  startedId = reportId.value = undefined
  await run(async () => {
    startedId = (await call<StartedJob>('POST', '/import', { ownerId: defaultOwnerId.value, 'overwrite-existing': isOverwriting.value, 'dry-run': isDryRun }, file.value)).jobId
    await importStarted()
  })
}
</script>

<template>
  <PageHeader title="Export and import"><RouterLink v-if="isAdministrator" class="button" :to="{ name: 'exports' }">Files of exports</RouterLink></PageHeader>
  <form class="card" aria-labelledby="export-title" @submit.prevent="exportFile">
    <div class="card-header"><h2 id="export-title">Export</h2><button type="submit" class="primary" :disabled="isBusy || (what !== 'own' && isExporting)">{{ what === 'own' ? 'Download the file' : isExporting ? 'Running…' : 'Create the file' }}</button></div>
    <FieldRow v-slot="{ field }" label="Service groups">
      <select v-bind="field" v-model="what">
        <option value="own">my own</option>
        <template v-if="isAdministrator">
          <option value="all">all</option>
          <option value="owner">of an owner</option>
          <option value="outboundMigrations">that are being given to another SMP</option>
        </template>
      </select>
    </FieldRow>
    <FieldRow v-if="what === 'owner'" v-slot="{ field }" label="Owner">
      <select v-bind="field" v-model="ownerId"><option v-for="o in owners" :key="o.id" :value="o.id">{{ o.userName }}</option></select>
    </FieldRow>
    <FieldRow v-slot="{ field }" label="Business cards"><label class="check"><input v-bind="field" v-model="withBusinessCards" type="checkbox" /> Include the business cards</label></FieldRow>
    <p v-if="isExporting" class="message" role="status">An export is running.</p>
    <p v-else-if="exported && !exported.success" class="message error" role="alert">The export has failed: {{ exported.result }}</p>
    <p v-else-if="exported" class="message success" role="status">The export has ended. <RouterLink :to="{ name: 'exports' }">Open the files</RouterLink></p>
  </form>
  <form v-if="isAdministrator" class="card" aria-labelledby="import-title" @submit.prevent="importFile(false)">
    <div class="card-header">
      <h2 id="import-title">Import</h2>
      <div class="commands">
        <button type="button" :disabled="isBusy || isRunning" @click="importFile(true)">Only check the file</button>
        <button type="submit" class="primary" :disabled="isBusy || isRunning">{{ isBusy ? 'Please wait…' : 'Import' }}</button>
      </div>
    </div>
    <p v-if="isRunning" class="message" role="status">An import is running. Its result appears here when it is done, and stays in the jobs.</p>
    <FieldRow v-slot="{ field }" label="File" required help="An export of this server or of phoss-SMP (XML).">
      <input v-bind="field" type="file" accept=".xml,application/xml,text/xml" @change="file = ($event.target as HTMLInputElement).files?.[0]" />
    </FieldRow>
    <FieldRow v-slot="{ field }" label="Owner" help="Of the service groups whose owner in the file does not exist here.">
      <select v-bind="field" v-model="defaultOwnerId"><option v-for="o in owners" :key="o.id" :value="o.id">{{ o.userName }}</option></select>
    </FieldRow>
    <FieldRow v-slot="{ field }" label="Existing ones"><label class="check"><input v-bind="field" v-model="isOverwriting" type="checkbox" /> Replace what is here already</label></FieldRow>
  </form>
  <ImportReportCard v-if="reportId" :key="reportId" :job-id="reportId" />
</template>
