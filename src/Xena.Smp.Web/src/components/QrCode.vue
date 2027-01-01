<script setup lang="ts">
import qrcode from 'qrcode-generator'
import { computed } from 'vue'

// Drawn here, not by a service: the text has the secret of the login.
const props = defineProps<{ text: string; label: string }>()
const code = computed(() => {
  const qr = qrcode(0, 'M')
  qr.addData(props.text, 'Byte')
  qr.make()
  const size = qr.getModuleCount()
  let path = ''
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      if (qr.isDark(y, x)) {
        path += `M${x + 4} ${y + 4}h1v1h-1z`
      }
    }
  }

  return { path, size: size + 8 }
})
</script>

<template>
  <svg class="qr" role="img" :aria-label="label" :viewBox="`0 0 ${code.size} ${code.size}`" shape-rendering="crispEdges">
    <rect width="100%" height="100%" fill="#fff" />
    <path :d="code.path" fill="#000" />
  </svg>
</template>
