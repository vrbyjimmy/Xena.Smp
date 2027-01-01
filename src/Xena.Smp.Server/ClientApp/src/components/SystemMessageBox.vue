<script setup lang="ts">
import { computed } from 'vue'
import type { SystemMessage } from '../api'
import { application } from '../application'
import { parseMarkdown } from '../markdown'
import MarkdownText from './MarkdownText.vue'

// The message of the administrators, with a little Markdown unless the configuration says no.
const props = defineProps<{ message: SystemMessage | undefined }>()
const blocks = computed(() => (application.systemMessageMarkdown && props.message?.message ? parseMarkdown(props.message.message) : undefined))
</script>

<template>
  <div v-if="message?.message" class="message system-message" :class="message.type"><MarkdownText v-if="blocks" :blocks="blocks" /><p v-else>{{ message.message }}</p></div>
</template>
