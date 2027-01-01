<script setup lang="ts">
// The bar at the top of every page: what it is and everything that can be done; in a form the last one is to save.
import PageHelp from './PageHelp.vue'

defineProps<{ title: string; subtitle?: string | null }>()
</script>

<template>
  <header class="page-header">
    <div class="titles">
      <h1>{{ title }}</h1>
      <p v-if="subtitle" class="subtitle">{{ subtitle }}</p>
    </div>
    <div class="commands"><slot /></div>
  </header>
  <PageHelp />
</template>
