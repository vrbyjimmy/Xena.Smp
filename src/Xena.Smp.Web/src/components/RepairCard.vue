<script setup lang="ts">
import { computed, onMounted, ref, shallowRef } from 'vue'
import { call, get, type Page, type SmlRepairAction } from '../api'
import { plural } from '../text'
import { ask, attempt } from '../ui'

// The participants of one difference between the service groups and the SML. Nothing is selected before the user does it.
const props = defineProps<{ comparisonId: string; title: string; actions: { action: SmlRepairAction; label: string; question: string; isDangerous?: boolean }[] }>()
const emit = defineEmits<{ started: [] }>()
const pageSize = 25
const path = '/sml/comparisons/' + encodeURIComponent(props.comparisonId)
const page = shallowRef<Page<string>>()
const pageNumber = ref(1)
const search = ref('')
const selected = ref(new Set<string>())
const isAll = ref(false)
const total = ref(0)
const pageCount = computed(() => Math.max(1, Math.ceil((page.value?.totalCount ?? 0) / pageSize)))
const count = computed(() => (isAll.value ? total.value : selected.value.size))
let timer: ReturnType<typeof setTimeout> | undefined
let last = 0

async function load() {
  const current = ++last
  await attempt(async () => {
    const result = await get<Page<string>>(path + '/participants', { action: props.actions[0]!.action, search: search.value.trim(), skip: (pageNumber.value - 1) * pageSize, take: pageSize })
    if (current === last) {
      page.value = result
      total.value = search.value.trim() ? total.value : result.totalCount
    }
  })
}

function go(number: number) {
  pageNumber.value = number
  void load()
}

function onInput() {
  clearTimeout(timer)
  timer = setTimeout(() => go(1), 300)
}

function toggle(id: string) {
  if (!selected.value.delete(id)) {
    selected.value.add(id)
  }
}

async function repair(a: (typeof props.actions)[number]) {
  if (
    (await ask({ title: a.label + '?', text: `${plural(count.value, 'participant')} selected. ${a.question}`, action: a.label, isDangerous: a.isDangerous ?? false })) &&
    (await attempt(() => call('POST', path + '/repair', undefined, { action: a.action, participants: isAll.value ? null : [...selected.value] })))
  ) {
    emit('started')
  }
}

onMounted(load)
</script>

<template>
  <section class="card" :aria-label="title">
    <div class="card-header">
      <h2>{{ title }}</h2>
      <div v-if="total > 0" class="commands">
        <button v-for="a in actions" :key="a.action" type="button" :class="{ danger: a.isDangerous }" :disabled="count === 0" @click="repair(a)">{{ a.label }}</button>
      </div>
    </div>
    <p v-if="!page" class="loading" role="status">Loading…</p>
    <p v-else-if="total === 0" class="empty">None.</p>
    <template v-else>
      <div class="filters">
        <input v-model="search" type="search" class="search-field" aria-label="Search by participant ID" placeholder="Search by participant ID" @input="onInput" />
        <label class="check"><input v-model="isAll" type="checkbox" /> All {{ total }}</label>
        <span class="check" role="status">{{ count }} selected</span>
      </div>
      <p v-if="page.items.length === 0" class="empty">Nothing was found.</p>
      <ul class="checks">
        <li v-for="id in page.items" :key="id"><label class="check"><input type="checkbox" :checked="isAll || selected.has(id)" :disabled="isAll" @change="toggle(id)" /> {{ id }}</label></li>
      </ul>
      <nav v-if="pageCount > 1" class="paging" :aria-label="'Pages: ' + title">
        <button type="button" :disabled="pageNumber <= 1" @click="go(pageNumber - 1)">Previous</button>
        <span>Page {{ pageNumber }} of {{ pageCount }}</span>
        <button type="button" :disabled="pageNumber >= pageCount" @click="go(pageNumber + 1)">Next</button>
      </nav>
    </template>
  </section>
</template>
