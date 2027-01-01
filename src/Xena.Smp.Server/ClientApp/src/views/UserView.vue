<script setup lang="ts">
import { computed, reactive, ref, shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { call, get, type ApiToken, type User, type UserGroup } from '../api'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import TokenTable from '../components/TokenTable.vue'
import { useModel } from '../form'
import { loadSession, session } from '../session'
import { dayFromNow, formatTime, orNull } from '../text'
import { ask, attempt, notify } from '../ui'

interface Model {
  userName: string
  email: string | null
  firstName: string | null
  lastName: string | null
  description: string | null
  disabled: boolean
  groupIds: string[]
  password: string
}

const route = useRoute()
const router = useRouter()
const isNew = route.name === 'new-user'
const id = String(route.query.id ?? '')
const path = '/users/' + encodeURIComponent(id)
const isOwn = computed(() => !isNew && session.user?.id === id)
const { model, isChanged, set } = useModel<Model>({ userName: '', email: null, firstName: null, lastName: null, description: null, disabled: false, groupIds: [], password: '' })
const groups = ref<UserGroup[]>([])
const tokens = ref<ApiToken[]>([])
const current = shallowRef<User>()
const isBusy = ref(false)
const newPassword = ref('')
const newToken = reactive({ description: '', validTo: dayFromNow(365), password: '' })
const secret = ref('')

function show(u: User) {
  current.value = u
  set({ userName: u.userName, email: u.email, firstName: u.firstName, lastName: u.lastName, description: u.description, disabled: u.disabled, groupIds: [...u.groupIds], password: '' })
}

const loadTokens = async () => (tokens.value = await get<ApiToken[]>(path + '/api-tokens'))

async function load() {
  groups.value = await get<UserGroup[]>('/user-groups')
  if (!isNew) {
    show(await get<User>(path))
    await loadTokens()
  }
}

async function save() {
  const m = model.value
  const values = {
    userName: m.userName, email: orNull(m.email), firstName: orNull(m.firstName), lastName: orNull(m.lastName), description: orNull(m.description), disabled: m.disabled, groupIds: m.groupIds,
    locale: current.value?.locale ?? null,
  }
  if (isNew) {
    const u = await call<User>('POST', '/users', undefined, { ...values, password: m.password })
    notify('The user was created.')
    return () => router.replace({ name: 'user', query: { id: u.id } })
  }

  show(await call<User>('PUT', path, undefined, { version: current.value!.version, ...values }))
  notify('The user was saved.')
  if (isOwn.value) {
    await attempt(loadSession)
  }
}

/** Does something with the user that is not in the form, and reads the user again; what was entered stays. */
async function run(work: () => Promise<unknown>, done: string) {
  isBusy.value = true
  const isDone = await attempt(async () => {
    await work()
    const u = await get<User>(path)
    current.value = { ...u, version: current.value!.version }
  })
  isBusy.value = false
  if (isDone) {
    notify(done)
  }

  return isDone
}

async function setPassword() {
  if (
    (await ask({ title: 'Set the password?', text: 'The password of before does not work any more, and all logins of the user end.', action: 'Set it', isDangerous: true })) &&
    (await run(() => call('PUT', path + '/password', undefined, { password: newPassword.value }), 'The password was set.'))
  ) {
    newPassword.value = ''
  }
}

const unlock = () => run(() => call('POST', path + '/unlock'), 'The user can log in again.')

async function removeTwoFactor() {
  if (await ask({ title: 'Turn the two-factor login off?', text: 'For a user who has lost the authenticator app and the recovery codes. The login needs only the password then.', action: 'Turn it off', isDangerous: true })) {
    await run(() => call('DELETE', path + '/two-factor'), 'The two-factor login is off.')
  }
}

async function createToken() {
  isBusy.value = true
  await attempt(async () => {
    // to the end of the day, in the time zone of the browser
    const end = newToken.validTo ? new Date(newToken.validTo + 'T23:59:59').toISOString() : null
    secret.value = (await call<{ secret: string }>('POST', path + '/api-tokens', undefined, { description: orNull(newToken.description), expirationDateTime: end, currentPassword: newToken.password })).secret
    Object.assign(newToken, { description: '', password: '' })
    await loadTokens()
  })
  isBusy.value = false
}

async function remove() {
  if (
    (await ask({
      title: 'Delete the user?', text: `${current.value!.userName}\n\nThe service groups of the user stay, and so does the user in the audit trail.`, action: 'Delete', isDangerous: true,
    })) &&
    (await attempt(() => call('DELETE', path)))
  ) {
    notify('The user was deleted.')
    set(model.value)
    await router.replace({ name: 'users' })
  }
}
</script>

<template>
  <FormPage :title="isNew ? 'New user' : 'User'" :subtitle="current?.userName ?? null" :load="load" :save="save" :is-changed="isChanged || secret !== ''">
    <template #commands>
      <template v-if="!isNew">
        <button v-if="current?.lockedOutUntil && !isOwn" type="button" :disabled="isBusy" @click="unlock">Unlock</button>
        <button v-if="current?.twoFactor && !isOwn" type="button" :disabled="isBusy" @click="removeTwoFactor">Turn the two-factor login off</button>
        <button v-if="!isOwn" type="button" class="danger" @click="remove">Delete</button>
      </template>
    </template>
    <p v-if="current?.lockedOutUntil" class="message warning">Too many wrong passwords: the user can not log in until {{ formatTime(current.lockedOutUntil) }}.</p>
    <section class="card">
      <FieldRow v-slot="{ field }" label="User name" name="userName" required><input v-bind="field" v-model="model.userName" type="text" autocomplete="off" spellcheck="false" autocapitalize="off" /></FieldRow>
      <FieldRow v-if="isNew" v-slot="{ field }" label="Password" name="password" required><input v-bind="field" v-model="model.password" type="password" autocomplete="new-password" /></FieldRow>
      <FieldRow v-slot="{ field }" label="E-mail" name="email"><input v-bind="field" v-model="model.email" type="email" autocomplete="off" /></FieldRow>
      <FieldRow v-slot="{ field }" label="First name" name="firstName"><input v-bind="field" v-model="model.firstName" type="text" autocomplete="off" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Last name" name="lastName"><input v-bind="field" v-model="model.lastName" type="text" autocomplete="off" /></FieldRow>
      <FieldRow v-slot="{ field }" label="Description" name="description"><textarea v-bind="field" v-model="model.description" rows="2" /></FieldRow>
      <FieldRow label="User groups" name="groupIds" group help="The rights of the user are those of the groups. Without a group that allows the login, only the own API tokens work.">
        <template #default="{ field }">
          <div v-bind="field" class="choices">
            <label v-for="g in groups" :key="g.id" class="check"><input v-model="model.groupIds" type="checkbox" :value="g.id" /> {{ g.name }}</label>
          </div>
        </template>
      </FieldRow>
      <FieldRow v-if="!isOwn" v-slot="{ field }" label="Disabled" name="disabled"><label class="check"><input v-bind="field" v-model="model.disabled" type="checkbox" /> The user can not log in or use the REST API</label></FieldRow>
      <FieldRow v-if="current" label="Logins" group>
        <p class="text">{{ current.lastLoginDateTime ? `${current.loginCount}, the last one ${formatTime(current.lastLoginDateTime)}` : 'never' }}. The two-factor login is {{ current.twoFactor?.enabled ? 'on' : 'off' }}.</p>
      </FieldRow>
    </section>
    <template #below>
      <template v-if="!isNew">
        <form v-if="!isOwn" class="card" aria-labelledby="password-title" @submit.prevent="setPassword">
          <div class="card-header"><h2 id="password-title">Password</h2><button type="submit" :disabled="isBusy || !newPassword">Set the password</button></div>
          <FieldRow v-slot="{ field }" label="New password"><input v-bind="field" v-model="newPassword" type="password" autocomplete="new-password" required /></FieldRow>
        </form>
        <form class="card" aria-labelledby="token-title" @submit.prevent="createToken">
          <div class="card-header"><h2 id="token-title">New API token</h2><button type="submit" :disabled="isBusy || !newToken.password">Create the token</button></div>
          <div v-if="secret" class="message warning">
            <p>Keep this token in a safe place. It is not shown again.<br /><span class="secret">{{ secret }}</span></p>
            <button type="button" @click="secret = ''">I have kept it</button>
          </div>
          <FieldRow v-slot="{ field }" label="Description" help="What it is for."><input v-bind="field" v-model="newToken.description" type="text" autocomplete="off" /></FieldRow>
          <FieldRow v-slot="{ field }" label="Valid to" help="Empty = unlimited."><input v-bind="field" v-model="newToken.validTo" type="date" class="short" :min="dayFromNow(0)" /></FieldRow>
          <FieldRow v-slot="{ field }" label="Your password"><input v-bind="field" v-model="newToken.password" type="password" autocomplete="current-password" required /></FieldRow>
        </form>
        <div class="section-header"><h2>API tokens</h2></div>
        <p v-if="tokens.length === 0" class="empty">The user has no API token.</p>
        <TokenTable v-else :tokens="tokens" @changed="attempt(loadTokens)" />
      </template>
    </template>
  </FormPage>
</template>
