<script setup lang="ts">
import { computed, useId } from 'vue'
import type { IdentifierInput, IdentifierKind, SchemeOptions } from '../api'
import { useIdentifierNames } from '../identifierNames'
import FieldRow from './FieldRow.vue'
import IdentifierName from './IdentifierName.vue'

// Scheme and value of a new identifier. A whole `scheme::value` pasted as the value is split.
const props = defineProps<{ label: string; name: string; options: SchemeOptions; placeholder?: string; /** Offers the known ones, and names the one that is entered. */ known?: IdentifierKind }>()
const model = defineModel<IdentifierInput>({ required: true })
const listId = useId()
const { lists } = props.known ? useIdentifierNames() : { lists: undefined }
const prefix = computed(() => model.value.scheme + '::')
const offered = computed(() => (props.known && lists ? lists[props.known].value.filter((n) => n.state === 'active' && n.id.startsWith(prefix.value)) : []))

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
    <input v-bind="field" v-model="model.value" type="text" spellcheck="false" autocapitalize="off" :placeholder="placeholder" @paste="onPaste" :list="known ? listId : undefined" />
    <datalist v-if="known" :id="listId"><option v-for="n in offered" :key="n.id" :value="n.id.slice(prefix.length)">{{ n.name }}</option></datalist>
    <IdentifierName v-if="known" :id="prefix + model.value" />
  </FieldRow>
</template>
