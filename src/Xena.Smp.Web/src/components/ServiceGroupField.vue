<script setup lang="ts">
import { onBeforeUnmount, ref, useId } from 'vue'
import { get, type Page, type ServiceGroupSummary } from '../api'
import FieldRow from './FieldRow.vue'

// The service group of something new: typed, or chosen from those that have the typed text.
const model = defineModel<string>({ required: true })
const listId = useId()
const suggestions = ref<ServiceGroupSummary[]>([])
let timer: ReturnType<typeof setTimeout> | undefined
let running: AbortController | undefined

function suggest() {
  clearTimeout(timer)
  timer = setTimeout(async () => {
    running?.abort()
    running = new AbortController()
    try {
      suggestions.value = (await get<Page<ServiceGroupSummary>>('/service-groups', { search: model.value.trim(), take: 20 }, running.signal)).items
    } catch {
      // only a help
    }
  }, 200)
}

onBeforeUnmount(() => {
  clearTimeout(timer)
  running?.abort()
})
</script>

<template>
  <FieldRow v-slot="{ field }" label="Service group" name="serviceGroupId" required>
    <input
      v-bind="field" v-model="model" type="text" :list="listId" spellcheck="false" autocapitalize="off" autocomplete="off" placeholder="Search by participant ID"
      @focus="suggest" @input="suggest" />
    <datalist :id="listId">
      <option v-for="s in suggestions" :key="s.participant.id" :value="s.participant.id">{{ s.businessCardName }}</option>
    </datalist>
  </FieldRow>
</template>
