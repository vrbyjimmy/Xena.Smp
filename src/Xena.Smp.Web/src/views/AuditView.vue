<script setup lang="ts">
import { onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { get, getAll, type AuditEntry, type Owner } from '../api'
import PageHeader from '../components/PageHeader.vue'
import { reloadAfterLogin } from '../form'
import { describeAction, formatTime } from '../text'
import { attempt, messageOf } from '../ui'

// The trail is long and grows: it has no number of pages, only "older ones".
const route = useRoute()
const router = useRouter()
const names = ['from', 'to', 'userId', 'type', 'success', 'text'] as const
const filter = reactive(Object.fromEntries(names.map((n) => [n, String(route.query[n] ?? '')])) as Record<(typeof names)[number], string>)
const users = ref<Owner[]>([])
const entries = ref<AuditEntry[]>([])
const next = ref<number | null>(null)
const error = ref<string>()
const isLoading = ref(true)
let running: AbortController | undefined
let timer: ReturnType<typeof setTimeout> | undefined

/** The start of a day in the time zone of the browser. */
function startOf(day: string, addedDays = 0): string | null {
  const [y, m, d] = day.split('-').map(Number)
  return y && m && d ? new Date(y, m - 1, d + addedDays).toISOString() : null
}

async function load(before: number | null = null) {
  running?.abort()
  const current = (running = new AbortController())
  isLoading.value = true
  error.value = undefined
  try {
    const page = await get<{ items: AuditEntry[]; next: number | null }>(
      '/audit', { before, take: 50, from: startOf(filter.from), to: startOf(filter.to, 1), userId: filter.userId, type: filter.type, success: filter.success, text: filter.text.trim() }, current.signal)
    entries.value = before === null ? page.items : [...entries.value, ...page.items]
    next.value = page.next
  } catch (e) {
    if (!current.signal.aborted) {
      error.value = messageOf(e)
    }
  } finally {
    if (running === current) {
      isLoading.value = false
    }
  }
}

watch(filter, () => {
  clearTimeout(timer)
  timer = setTimeout(() => {
    void router.replace({ query: Object.fromEntries(names.filter((n) => filter[n]).map((n) => [n, filter[n]])) })
    void load()
  }, 300)
})
onMounted(() => {
  void load()
  void attempt(async () => (users.value = await getAll<Owner>('/owners')))
})
reloadAfterLogin(() => error.value !== undefined, () => load())
onBeforeUnmount(() => {
  clearTimeout(timer)
  running?.abort()
})
</script>

<template>
  <PageHeader title="Audit trail">
    <form class="search" role="search" @submit.prevent><input v-model="filter.text" type="search" aria-label="Search in the actions" placeholder="Search in the actions" /></form>
  </PageHeader>
  <section class="card filters" aria-label="Filter">
    <label class="filter">From <input v-model="filter.from" type="date" /></label>
    <label class="filter">To <input v-model="filter.to" type="date" /></label>
    <label class="filter">User
      <select v-model="filter.userId"><option value="">all</option><option v-for="u in users" :key="u.id" :value="u.id">{{ u.userName }}</option></select>
    </label>
    <label class="filter">Action
      <select v-model="filter.type"><option value="">all</option><option v-for="t in ['create', 'modify', 'delete', 'undelete', 'execute']" :key="t" :value="t">{{ t }}</option></select>
    </label>
    <label class="filter">Result
      <select v-model="filter.success"><option value="">all</option><option value="true">done</option><option value="false">failed</option></select>
    </label>
  </section>
  <div v-if="error" class="message error" role="alert">
    <p>{{ error }}</p>
    <button type="button" @click="load()">Try again</button>
  </div>
  <div :aria-busy="isLoading">
    <p v-if="entries.length === 0 && !error" class="empty" role="status">{{ isLoading ? 'Loading…' : 'Nothing was found.' }}</p>
    <table v-if="entries.length > 0" class="list card">
      <thead><tr><th>Time</th><th>User</th><th>Action</th><th>Object</th><th>Details</th></tr></thead>
      <tbody>
        <tr v-for="e in entries" :key="e.id">
          <td data-label="Time">{{ formatTime(e.dateTime) }}</td>
          <td data-label="User">{{ e.userName ?? (e.userId === '$system$' ? 'the system' : 'deleted user') }}</td>
          <td data-label="Action">{{ e.type }} <span v-if="!e.success" class="badge error">failed</span></td>
          <td data-label="Object">{{ describeAction(e.action).object }}</td>
          <td data-label="Details">{{ describeAction(e.action).details || '–' }}</td>
        </tr>
      </tbody>
    </table>
    <nav v-if="next !== null" class="paging" aria-label="Pages"><button type="button" :disabled="isLoading" @click="load(next)">Older entries</button></nav>
  </div>
</template>
