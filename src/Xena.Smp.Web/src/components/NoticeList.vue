<script setup lang="ts">
import { dismiss, notices } from '../ui'
</script>

<template>
  <div class="notices" aria-live="polite">
    <div v-for="n in notices" :key="n.id" class="notice" :class="{ error: n.isError }">
      <p>{{ n.text }}</p>
      <button v-if="n.isError" type="button" class="link" aria-label="Close the notice" @click="dismiss(n.id)">✕</button>
    </div>
  </div>
</template>
