<script setup lang="ts" generic="P extends keyof ListRows">
import { computed, onBeforeUnmount, ref, shallowRef, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { get, type ListRows, type Page } from '../api'
import { reloadAfterLogin } from '../form'
import { messageOf } from '../ui'
import PageHeader from './PageHeader.vue'

// A searched and paged list. The search and the page are in the address, so that "back" returns to them.
const props = defineProps<{ title: string; path: P; searchLabel: string; empty: string }>()
const pageSize = 25
const route = useRoute()
const router = useRouter()
const routeName = route.name
const search = computed(() => String(route.query.search ?? ''))
const pageNumber = computed(() => Math.max(1, Math.floor(Number(route.query.page)) || 1))
const text = ref(search.value)
const page = shallowRef<Page<ListRows[P]>>()
const error = ref<string>()
const isLoading = ref(false)
const pageCount = computed(() => Math.max(1, Math.ceil((page.value?.totalCount ?? 0) / pageSize)))
let running: AbortController | undefined
let timer: ReturnType<typeof setTimeout> | undefined

async function load() {
  running?.abort()
  const current = (running = new AbortController())
  isLoading.value = true
  error.value = undefined
  try {
    const result = await get<Page<ListRows[P]>>(props.path, { search: search.value, skip: (pageNumber.value - 1) * pageSize, take: pageSize }, current.signal)
    if (result.items.length === 0 && result.totalCount > 0) {
      // the last row of the last page was deleted
      go(search.value, Math.ceil(result.totalCount / pageSize))
      return
    }

    page.value = result
  } catch (e) {
    if (!current.signal.aborted) {
      page.value = undefined
      error.value = messageOf(e)
    }
  } finally {
    if (running === current) {
      isLoading.value = false
    }
  }
}

function go(newSearch: string, number: number) {
  clearTimeout(timer)
  void router.replace({ query: { ...(newSearch ? { search: newSearch } : {}), ...(number > 1 ? { page: number } : {}) } })
}

function onInput() {
  clearTimeout(timer)
  timer = setTimeout(() => go(text.value.trim(), 1), 300)
}

watch([search, pageNumber], ([newSearch]) => {
  if (route.name !== routeName) {
    return
  }

  if (newSearch !== text.value.trim()) {
    text.value = newSearch
  }

  void load()
}, { immediate: true })
reloadAfterLogin(() => error.value !== undefined, load)
onBeforeUnmount(() => {
  clearTimeout(timer)
  running?.abort()
})
defineExpose({ load })
</script>

<template>
  <PageHeader :title="title" :subtitle="page ? `${page.totalCount} ${search ? 'found' : 'in total'}` : ''">
    <form class="search" role="search" @submit.prevent="go(text.trim(), 1)">
      <input v-model="text" type="search" :aria-label="searchLabel" :placeholder="searchLabel" @input="onInput" />
    </form>
    <slot name="commands" />
  </PageHeader>
  <div v-if="error" class="message error" role="alert">
    <p>{{ error }}</p>
    <button type="button" @click="load">Try again</button>
  </div>
  <p v-else-if="!page" class="loading" role="status">Loading…</p>
  <div v-else :aria-busy="isLoading">
    <p v-if="page.items.length === 0" class="empty">{{ search ? 'Nothing was found.' : empty }}</p>
    <slot v-else :items="page.items" />
    <nav v-if="pageCount > 1" class="paging" aria-label="Pages">
      <button type="button" :disabled="pageNumber <= 1" @click="go(search, pageNumber - 1)">Previous</button>
      <span>Page {{ pageNumber }} of {{ pageCount }}</span>
      <button type="button" :disabled="pageNumber >= pageCount" @click="go(search, pageNumber + 1)">Next</button>
    </nav>
  </div>
</template>
