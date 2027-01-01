<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'

// A filter of a list, which is in the address. The first option is the one without a parameter.
const props = defineProps<{ label: string; name: string; options: { value: string; title: string }[]; /** Another filter that means nothing any more when this one changes. */ resets?: string }>()
const route = useRoute()
const router = useRouter()
const value = computed({
  get: () => String(route.query[props.name] ?? props.options[0]!.value),
  set: (v) => {
    const { page: _, [props.name]: __, [props.resets ?? '']: ___, ...others } = route.query
    void router.replace({ query: v === props.options[0]!.value ? others : { ...others, [props.name]: v } })
  },
})
</script>

<template>
  <label class="filter">{{ label }} <select v-model="value"><option v-for="o in options" :key="o.value" :value="o.value">{{ o.title }}</option></select></label>
</template>
