<script setup lang="ts">
import { nextTick, onMounted, ref, useTemplateRef } from 'vue'
import { ApiError } from '../api'
import { guardChanges, provideFormErrors, reloadAfterLogin } from '../form'
import { ask, messageOf } from '../ui'
import PageHeader from './PageHeader.vue'

// The page of one record: loads it, saves it by the one button and shows what the server refused.
const props = defineProps<{
  title: string
  subtitle?: string | null
  load: () => Promise<void>
  /** Saves; the page it leads to, or nothing to stay. */
  save: () => Promise<void | (() => unknown)>
  isChanged: boolean
}>()

const isLoaded = ref(false)
const isSaving = ref(false)
const loadError = ref<string>()
const isOutdated = ref(false)
const form = useTemplateRef<HTMLFormElement>('form')
const { errors, general, clear, show } = provideFormErrors()
let isLeaving = false
guardChanges(() => props.isChanged && !isLeaving)

async function reload() {
  loadError.value = undefined
  clear()
  isOutdated.value = false
  try {
    await props.load()
    isLoaded.value = true
  } catch (e) {
    loadError.value = messageOf(e)
  }
}

async function reloadOutdated() {
  if (await ask({ title: 'Load the record again?', text: 'What you changed on this page is lost; then enter it again.', action: 'Load again', isDangerous: true })) {
    await reload()
  }
}

async function submit() {
  if (isSaving.value) {
    return
  }

  isSaving.value = true
  clear()
  isOutdated.value = false
  try {
    const next = await props.save()
    if (next) {
      isLeaving = true
      await next()
      isLeaving = false
    }
  } catch (e) {
    isOutdated.value = e instanceof ApiError && e.has('Outdated')
    show(e)
    await nextTick()
    if (errors.items.length > 0) {
      const target = general.value.length > 0 ? form.value?.querySelector<HTMLElement>('.form-errors') : form.value?.querySelector<HTMLElement>('[aria-invalid=true]')
      target?.focus()
      target?.scrollIntoView({ block: 'center' })
    }
  } finally {
    isSaving.value = false
  }
}

onMounted(reload)
reloadAfterLogin(() => loadError.value !== undefined, reload)
defineExpose({ reload })
</script>

<template>
  <form ref="form" novalidate @submit.prevent="submit">
    <PageHeader :title="title" :subtitle="subtitle">
      <template v-if="isLoaded">
        <slot name="commands" />
        <button type="submit" class="primary" :disabled="isSaving">{{ isSaving ? 'Saving…' : 'Save' }}</button>
      </template>
    </PageHeader>
    <div v-if="loadError" class="message error" role="alert">
      <p>{{ loadError }}</p>
      <button type="button" @click="reload">Try again</button>
    </div>
    <p v-else-if="!isLoaded" class="loading" role="status">Loading…</p>
    <div v-if="general.length > 0" class="message error form-errors" role="alert" tabindex="-1">
      <p v-for="(e, i) in general" :key="i">{{ e.message }}</p>
      <button v-if="isOutdated" type="button" @click="reloadOutdated">Load again</button>
    </div>
    <template v-if="isLoaded && !loadError"><slot /></template>
  </form>
  <slot v-if="isLoaded && !loadError" name="below" />
</template>
