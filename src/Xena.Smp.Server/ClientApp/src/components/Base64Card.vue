<script setup lang="ts">
import { ref } from 'vue'
import { decodeBase64, encodeBase64 } from '../base64'
import FieldRow from './FieldRow.vue'

const text = ref('')
const base64 = ref('')
const error = ref('')

function convert(work: () => void) {
  error.value = ''
  try {
    work()
  } catch {
    error.value = 'This is no Base64 of a text in UTF-8.'
  }
}
</script>

<template>
  <section class="card" aria-labelledby="base64-title">
    <h2 id="base64-title">Base64</h2>
    <FieldRow v-slot="{ field }" label="Text" help="Nothing of it leaves the browser."><textarea v-bind="field" v-model="text" rows="3" /></FieldRow>
    <FieldRow v-slot="{ field }" label="Base64"><textarea v-bind="field" v-model="base64" rows="3" /></FieldRow>
    <p v-if="error" class="message error" role="alert">{{ error }}</p>
    <div class="commands">
      <button type="button" @click="convert(() => (base64 = encodeBase64(text)))">Encode the text</button>
      <button type="button" @click="convert(() => (text = decodeBase64(base64)))">Decode the Base64</button>
    </div>
  </section>
</template>
