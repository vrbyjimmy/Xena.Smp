<script setup lang="ts">
import { computed } from 'vue'
import type { Certificate } from '../api'
import { formatTime, getValidity } from '../text'

const props = defineProps<{ certificate: Certificate }>()
const validity = computed(() => getValidity(props.certificate.notBefore, props.certificate.notAfter))
</script>

<template>
  <p v-if="!certificate.isValid" class="error">The stored certificate can not be read.</p>
  <dl v-else class="certificate">
    <dt>Subject</dt><dd>{{ certificate.subject }}</dd>
    <dt>Issuer</dt><dd>{{ certificate.issuer }}</dd>
    <dt>Serial number</dt><dd>{{ certificate.serialNumber }}</dd>
    <dt>Valid</dt>
    <dd>
      {{ formatTime(certificate.notBefore) }} – {{ formatTime(certificate.notAfter) }}
      <span v-if="validity !== 'valid'" class="badge warning">{{ validity === 'ended' ? 'expired' : 'not valid yet' }}</span>
    </dd>
  </dl>
</template>
