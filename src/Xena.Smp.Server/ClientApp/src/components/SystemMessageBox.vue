<script setup lang="ts">
import { computed, h, type FunctionalComponent } from 'vue'
import type { SystemMessage } from '../api'
import { application } from '../application'
import { parseMarkdown, type Inline } from '../markdown'

// The message of the administrators, with a little Markdown unless the configuration says no.
const props = defineProps<{ message: SystemMessage | undefined }>()
const blocks = computed(() => (application.systemMessageMarkdown && props.message?.message ? parseMarkdown(props.message.message) : undefined))

const inline = (content: Inline[]) =>
  content.map((c) =>
    c.kind === 'text' ? c.text
    : c.kind === 'break' ? h('br')
    : c.kind === 'link' ? h('a', { href: c.url, target: '_blank', rel: 'noopener noreferrer' }, c.text)
    : h(c.kind, c.text))

const MarkdownText: FunctionalComponent = () =>
  blocks.value?.map((b) =>
    'items' in b ? h(b.kind, b.items.map((i) => h('li', inline(i))))
    : h('p', b.kind === 'heading' ? h('strong', inline(b.content)) : inline(b.content)))
</script>

<template>
  <div v-if="message?.message" class="message system-message" :class="message.type"><MarkdownText v-if="blocks" /><p v-else>{{ message.message }}</p></div>
</template>
