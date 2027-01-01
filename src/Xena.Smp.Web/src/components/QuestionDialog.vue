<script setup lang="ts">
import { nextTick, ref, useTemplateRef, watch } from 'vue'
import { question, type Answer } from '../ui'

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const option = ref(false)

function answer(value: Answer | null) {
  // gives the focus back to where it was, which removing the dialog does not
  dialog.value?.close()
  question.value?.resolve(value)
}

watch(question, async (q) => {
  option.value = q?.optionValue ?? false
  await nextTick()
  if (q && !dialog.value?.open) {
    dialog.value?.showModal()
  }
})
</script>

<template>
  <dialog v-if="question" ref="dialog" aria-labelledby="question-title" @cancel.prevent="answer(null)">
    <form method="dialog" @submit.prevent="answer({ option })">
      <h2 id="question-title">{{ question.title }}</h2>
      <p class="text">{{ question.text }}</p>
      <label v-if="question.option" class="check"><input v-model="option" type="checkbox" /> {{ question.option }}</label>
      <div class="buttons">
        <button type="button" autofocus @click="answer(null)">Cancel</button>
        <button type="submit" :class="question.isDangerous ? 'danger' : 'primary'">{{ question.action }}</button>
      </div>
    </form>
  </dialog>
</template>
