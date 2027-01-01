<script setup lang="ts">
import { nextTick, onMounted, ref, useTemplateRef } from 'vue'
import { ApiError, get, type SystemMessage } from '../api'
import { application } from '../application'
import FieldRow from '../components/FieldRow.vue'
import SystemMessageBox from '../components/SystemMessageBox.vue'
import { logInWithCode, logInWithPassword, session } from '../session'
import { messageOf } from '../ui'

const userName = ref('')
const password = ref('')
const code = ref('')
const needsCode = ref(false)
const isBusy = ref(false)
const error = ref('')
const systemMessage = ref<SystemMessage>()
const form = useTemplateRef<HTMLFormElement>('form')

async function focus() {
  await nextTick()
  form.value?.querySelector<HTMLInputElement>('input')?.focus()
}

async function submit() {
  if (isBusy.value) {
    return
  }

  isBusy.value = true
  error.value = ''
  try {
    if (needsCode.value) {
      await logInWithCode(code.value.trim())
    } else {
      needsCode.value = await logInWithPassword(userName.value.trim(), password.value)
      password.value = ''
    }
  } catch (e) {
    error.value = messageOf(e)
    if (needsCode.value && !(e instanceof ApiError && (e.has('InvalidCode') || e.has('TooManyAttempts') || e.has('Unreachable')))) {
      // the step of the password is over
      needsCode.value = false
    }
  } finally {
    isBusy.value = false
    code.value = ''
  }

  await focus()
}

function startAgain() {
  needsCode.value = false
  error.value = ''
  void focus()
}

onMounted(async () => {
  void focus()
  try {
    systemMessage.value = await get<SystemMessage>('/system-message')
  } catch {
    // the login works without it
  }
})
</script>

<template>
  <div class="login">
    <form ref="form" class="card" aria-labelledby="login-title" @submit.prevent="submit">
      <img v-if="application.logo" class="logo" :src="application.logo" alt="" />
      <h1 id="login-title">{{ application.name }} administration</h1>
      <p v-if="application.isTest" class="message warning">This is a test system.</p>
      <SystemMessageBox :message="systemMessage" />
      <p v-if="session.ended" class="message warning">Your login has ended. Log in again to go on where you were.</p>
      <template v-if="!needsCode">
        <FieldRow v-slot="{ field }" label="User name"><input v-bind="field" v-model="userName" type="text" name="username" autocomplete="username" autocapitalize="off" spellcheck="false" required /></FieldRow>
        <FieldRow v-slot="{ field }" label="Password"><input v-bind="field" v-model="password" type="password" name="password" autocomplete="current-password" required /></FieldRow>
      </template>
      <FieldRow v-else label="Code" help="The code of your authenticator app, or one of your recovery codes.">
        <template #default="{ field }"><input v-bind="field" v-model="code" type="text" name="code" autocomplete="one-time-code" autocapitalize="off" spellcheck="false" required /></template>
      </FieldRow>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <div class="buttons">
        <a class="about" href="../public/">About this server</a>
        <button v-if="needsCode" type="button" @click="startAgain">Back</button>
        <button type="submit" class="primary" :disabled="isBusy">{{ needsCode ? 'Confirm' : 'Log in' }}</button>
      </div>
    </form>
  </div>
</template>
