<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { reloadAfterLogin } from '../form'
import { messageOf } from '../ui'
import PageHeader from './PageHeader.vue'

// A page that loads something and only shows it; what can be done is in its bar.
const props = defineProps<{ title: string; subtitle?: string | null; load: () => Promise<unknown> }>()
const isLoaded = ref(false)
const error = ref<string>()

async function reload() {
  error.value = undefined
  try {
    await props.load()
    isLoaded.value = true
  } catch (e) {
    error.value = messageOf(e)
  }
}

onMounted(reload)
reloadAfterLogin(() => error.value !== undefined, reload)
defineExpose({ reload })
</script>

<template>
  <PageHeader :title="title" :subtitle="subtitle"><slot v-if="isLoaded && !error" name="commands" /></PageHeader>
  <div v-if="error" class="message error" role="alert">
    <p>{{ error }}</p>
    <button type="button" @click="reload">Try again</button>
  </div>
  <p v-else-if="!isLoaded" class="loading" role="status">Loading…</p>
  <slot v-else />
</template>
