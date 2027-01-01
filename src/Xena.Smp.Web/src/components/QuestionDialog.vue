<script setup lang="ts">
import { nextTick, ref, useTemplateRef, watch } from 'vue'
import { question } from '../ui'

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const option = ref(false)
watch(question, async (q) => {
  option.value = q?.optionValue ?? false
  await nextTick()
  if (q && !dialog.value?.open) {
    dialog.value?.showModal()
  }
})
</script>

<template>
  <dialog v-if="question" ref="dialog" aria-labelledby="question-title" @cancel.prevent="question.resolve(null)">
    <form method="dialog" @submit.prevent="question.resolve({ option })">
      <h2 id="question-title">{{ question.title }}</h2>
      <p class="text">{{ question.text }}</p>
      <label v-if="question.option" class="check"><input v-model="option" type="checkbox" /> {{ question.option }}</label>
      <div class="buttons">
        <button type="button" autofocus @click="question.resolve(null)">Cancel</button>
        <button type="submit" :class="question.isDangerous ? 'danger' : 'primary'">{{ question.action }}</button>
      </div>
    </form>
  </dialog>
</template>
