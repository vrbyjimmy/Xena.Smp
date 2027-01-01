<script setup lang="ts">
import { ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { call } from '../api'
import { application } from '../application'
import { loadHelp } from '../help'
import { parseMarkdown, type Block } from '../markdown'
import { session } from '../session'
import { attempt } from '../ui'
import MarkdownText from './MarkdownText.vue'

// The help of a page. Who opens or closes it does so for all pages, and it stays so at the next login.
const load = loadHelp(String(useRoute().name))
const blocks = ref<Block[]>()

watch(() => session.user?.helpExpanded, async (isOpen) => {
  if (isOpen && load && !blocks.value) {
    await attempt(async () => (blocks.value = parseMarkdown((await load()).replaceAll('{directory}', application.directoryName))))
  }
}, { immediate: true })

async function toggle(e: Event) {
  const isOpen = (e.target as HTMLDetailsElement).open
  if (session.user && isOpen !== session.user.helpExpanded) {
    session.user.helpExpanded = isOpen
    await attempt(() => call('PUT', '/account/help', undefined, { expanded: isOpen }))
  }
}
</script>

<template>
  <details v-if="load" class="page-help" :open="session.user?.helpExpanded ?? false" @toggle="toggle">
    <summary>Help</summary>
    <MarkdownText v-if="blocks" :blocks="blocks" />
  </details>
</template>
