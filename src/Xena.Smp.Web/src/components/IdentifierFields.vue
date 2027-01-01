<script setup lang="ts">
import type { IdentifierInput, SchemeOptions } from '../api'
import FieldRow from './FieldRow.vue'

// Scheme and value of a new identifier. A whole `scheme::value` pasted as the value is split.
const props = defineProps<{ label: string; name: string; options: SchemeOptions; placeholder?: string }>()
const model = defineModel<IdentifierInput>({ required: true })

function onPaste(e: ClipboardEvent) {
  const text = e.clipboardData?.getData('text').trim() ?? ''
  const i = text.indexOf('::')

  // values of document types have '::' too: only when a scheme is before it
  if (i > 0 && /^[a-z0-9]+(-[a-z0-9]+)+$/.test(text.slice(0, i))) {
    e.preventDefault()
    model.value = { scheme: text.slice(0, i), value: text.slice(i + 2) }
  }
}
</script>

<template>
  <FieldRow v-slot="{ field }" :label="label + ' scheme'" :name="props.name + '.scheme'" :required="options.isMandatory">
    <input v-bind="field" v-model="model.scheme" type="text" spellcheck="false" autocapitalize="off" />
  </FieldRow>
  <FieldRow v-slot="{ field }" :label="label" :name="props.name + '.value'" required>
    <input v-bind="field" v-model="model.value" type="text" spellcheck="false" autocapitalize="off" :placeholder="placeholder" @paste="onPaste" />
  </FieldRow>
</template>
