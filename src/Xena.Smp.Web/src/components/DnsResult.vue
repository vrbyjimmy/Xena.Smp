<script setup lang="ts">
import type { DnsCheck } from '../api'
import { describeDns } from '../dns'

defineProps<{ check: DnsCheck | undefined }>()
</script>

<template>
  <span v-if="check" role="status"><span class="badge" :class="check.state === 'resolved' ? 'success' : 'warning'">{{ check.state === 'resolved' ? 'found' : check.state === 'notRegistered' ? 'not found' : 'no answer' }}</span> {{ describeDns(check) }}</span>
</template>
