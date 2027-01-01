<script setup lang="ts">
import { computed } from 'vue'
import { useIdentifierNames } from '../identifierNames'

// The readable name of an identifier, when it has one, and whether it should not be used any more.
const props = defineProps<{ id: string }>()
const { nameOf } = useIdentifierNames()
const name = computed(() => nameOf(props.id))
</script>

<template>
  <span v-if="name" class="identifier-name">{{ name.name }} <span v-if="name.state !== 'active'" class="badge warning">{{ name.state }}</span></span>
</template>
