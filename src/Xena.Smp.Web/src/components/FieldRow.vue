<script setup lang="ts">
import { computed, useId } from 'vue'
import { useFieldErrors } from '../form'

// A label with its input, and below it the help and what the server said about the field `name`. The input gets its
// attributes by `v-bind="field"` of the slot.
const props = defineProps<{ label: string; name?: string; help?: string; required?: boolean; group?: boolean }>()
const id = useId()
const errors = useFieldErrors(() => props.name)
const field = computed(() => {
  const describedBy = [props.help ? id + '-help' : '', errors.value.length > 0 ? id + '-error' : ''].filter(Boolean).join(' ')
  return {
    ...(props.group ? { role: 'group', 'aria-labelledby': id + '-label' } : { id }),
    'data-field': props.name,
    'aria-describedby': describedBy || undefined,
    'aria-invalid': errors.value.length > 0 ? (true as const) : undefined,
    'aria-required': props.required && !props.group ? (true as const) : undefined,
  }
})
</script>

<template>
  <div class="field">
    <component :is="group ? 'span' : 'label'" :id="id + '-label'" class="label" :for="group ? undefined : id">{{ label }}<span v-if="required" class="required" aria-hidden="true"> *</span></component>
    <div class="input">
      <slot :field="field" />
      <p v-if="help || $slots.help" :id="id + '-help'" class="help"><slot name="help">{{ help }}</slot></p>
      <p v-if="errors.length > 0" :id="id + '-error'" class="error">
        <span v-for="(e, i) in errors" :key="i">{{ e.message }}</span>
      </p>
    </div>
  </div>
</template>
