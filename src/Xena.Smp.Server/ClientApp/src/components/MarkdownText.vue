<script setup lang="ts">
import { h, type FunctionalComponent } from 'vue'
import type { Block, Inline } from '../markdown'

const props = defineProps<{ blocks: Block[] }>()

const inline = (content: Inline[]) =>
  content.map((c) =>
    c.kind === 'text' ? c.text
    : c.kind === 'break' ? h('br')
    : c.kind === 'link' ? h('a', { href: c.url, target: '_blank', rel: 'noopener noreferrer' }, c.text)
    : h(c.kind, c.text))

const Text: FunctionalComponent = () =>
  props.blocks.map((b) =>
    'items' in b ? h(b.kind, b.items.map((i) => h('li', inline(i))))
    : h('p', b.kind === 'heading' ? h('strong', inline(b.content)) : inline(b.content)))
</script>

<template><Text /></template>
