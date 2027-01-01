<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { call } from '../api'
import { application } from '../application'
import FieldRow from '../components/FieldRow.vue'
import PageHeader from '../components/PageHeader.vue'
import QrCode from '../components/QrCode.vue'
import { guardChanges } from '../form'
import { exclusive, loadSession, session } from '../session'
import { plural } from '../text'
import { attempt, notify } from '../ui'

const passwords = reactive({ current: '', next: '', repeated: '' })
const repeatedIsWrong = ref(false)
const twoFactorPassword = ref('')
const setup = ref<{ secret: string; uri: string }>()
const code = ref('')
const recoveryCodes = ref<string[]>([])
const isBusy = ref(false)
const user = computed(() => session.user)
const fullName = computed(() => [user.value?.firstName, user.value?.lastName].filter(Boolean).join(' '))

guardChanges(() => recoveryCodes.value.length > 0, 'The recovery codes are not shown again. Have you kept them?')

/** The calls renew the login: not beside one that keeps it. */
async function run(work: () => Promise<unknown>): Promise<boolean> {
  if (isBusy.value) {
    return false
  }

  isBusy.value = true
  try {
    return await attempt(() => exclusive(work))
  } finally {
    isBusy.value = false
  }
}

async function changePassword() {
  repeatedIsWrong.value = passwords.next !== passwords.repeated
  if (!repeatedIsWrong.value && (await run(() => call('PUT', '/account/password', undefined, { currentPassword: passwords.current, newPassword: passwords.next })))) {
    Object.assign(passwords, { current: '', next: '', repeated: '' })
    notify('The password was changed. All other logins of yours have ended.')
  }
}

async function start() {
  await run(async () => {
    setup.value = await call('POST', '/account/two-factor', undefined, { currentPassword: twoFactorPassword.value })
    twoFactorPassword.value = ''
  })
}

async function confirm() {
  const done = await run(async () => {
    recoveryCodes.value = (await call<{ recoveryCodes: string[] }>('POST', '/account/two-factor/confirm', undefined, { code: code.value.trim() })).recoveryCodes
    setup.value = undefined
  })
  code.value = ''
  if (done) {
    notify('The two-factor login is on.')
    await attempt(loadSession)
  }
}

async function renewCodes() {
  if (
    await run(async () => {
      recoveryCodes.value = (await call<{ recoveryCodes: string[] }>('POST', '/account/two-factor/recovery-codes', undefined, { currentPassword: twoFactorPassword.value })).recoveryCodes
      twoFactorPassword.value = ''
    })
  ) {
    notify('The recovery codes of before do not work any more.')
    await attempt(loadSession)
  }
}

async function disable() {
  if (
    await run(async () => {
      await call('POST', '/account/two-factor/disable', undefined, { currentPassword: twoFactorPassword.value })
      twoFactorPassword.value = ''
      recoveryCodes.value = []
    })
  ) {
    notify('The two-factor login is off.')
    await attempt(loadSession)
  }
}
</script>

<template>
  <PageHeader title="My account" :subtitle="user?.userName ?? null" />
  <dl class="card facts">
    <template v-if="fullName"><dt>Name</dt><dd>{{ fullName }}</dd></template>
    <template v-if="user?.email"><dt>E-mail</dt><dd>{{ user.email }}</dd></template>
    <dt>Rights</dt><dd>{{ user?.isAdministrator ? 'administrator' : 'user of the administration' }}</dd>
  </dl>
  <form class="card" @submit.prevent="changePassword">
    <div class="card-header"><h2>Password</h2><button type="submit" class="primary" :disabled="isBusy">Change the password</button></div>
    <input type="text" name="username" autocomplete="username" :value="user?.userName" class="hidden" tabindex="-1" aria-hidden="true" readonly />
    <FieldRow v-slot="{ field }" label="Current password"><input v-bind="field" v-model="passwords.current" type="password" autocomplete="current-password" required /></FieldRow>
    <FieldRow v-slot="{ field }" label="New password"><input v-bind="field" v-model="passwords.next" type="password" autocomplete="new-password" required /></FieldRow>
    <FieldRow v-slot="{ field }" label="New password again">
      <input v-bind="field" v-model="passwords.repeated" type="password" autocomplete="new-password" required />
      <p v-if="repeatedIsWrong" class="error" role="alert">This is another password than above.</p>
    </FieldRow>
  </form>
  <form v-if="application.twoFactorEnabled" class="card" aria-labelledby="two-factor-title" @submit.prevent="setup ? confirm() : user?.twoFactorEnabled ? renewCodes() : start()">
    <div class="card-header">
      <h2 id="two-factor-title">Two-factor login</h2>
      <div class="commands">
        <template v-if="setup">
          <button type="button" @click="setup = undefined">Cancel</button>
          <button type="submit" class="primary" :disabled="isBusy">Turn it on</button>
        </template>
        <template v-else-if="user?.twoFactorEnabled">
          <button type="button" class="danger" :disabled="isBusy || !twoFactorPassword" @click="disable">Turn it off</button>
          <button type="submit" :disabled="isBusy">New recovery codes</button>
        </template>
        <button v-else type="submit" class="primary" :disabled="isBusy">Set it up</button>
      </div>
    </div>
    <p>{{ user?.twoFactorEnabled ? `It is on: the login needs a code of your authenticator app. ${plural(user.recoveryCodeCount, 'recovery code is', 'recovery codes are')} left.` : 'It is off: the login needs only the password.' }}</p>
    <div v-if="recoveryCodes.length > 0" class="message warning">
      <p>Keep these recovery codes in a safe place. Each works once, in place of a code of the app. They are not shown again.</p>
      <ul class="recovery-codes"><li v-for="c in recoveryCodes" :key="c">{{ c }}</li></ul>
      <button type="button" @click="recoveryCodes = []">I have kept them</button>
    </div>
    <template v-if="setup">
      <p>Scan the picture with an authenticator app, or enter the secret there. Then enter the code that the app shows.</p>
      <div class="qr-box"><QrCode :text="setup.uri" label="QR code of the secret for the authenticator app" /></div>
      <FieldRow label="Secret" group><p class="text secret">{{ setup.secret }}</p></FieldRow>
      <FieldRow v-slot="{ field }" label="Code"><input v-bind="field" v-model="code" type="text" inputmode="numeric" autocomplete="one-time-code" class="short" required /></FieldRow>
    </template>
    <FieldRow v-else v-slot="{ field }" label="Current password"><input v-bind="field" v-model="twoFactorPassword" type="password" autocomplete="current-password" required /></FieldRow>
  </form>
</template>
