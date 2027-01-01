<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { get, type FormOptions, type Overview, type SystemMessage } from '../api'
import { application } from '../application'
import PageHeader from '../components/PageHeader.vue'
import SystemMessageBox from '../components/SystemMessageBox.vue'
import { reloadAfterLogin } from '../form'
import { loadFormOptions } from '../options'
import { session } from '../session'
import { messageOf } from '../ui'

const overview = ref<Overview>()
const options = ref<FormOptions>()
const message = ref<SystemMessage>()
const error = ref<string>()
const cards = computed(() =>
  overview.value === undefined
    ? []
    : [
        { title: 'Service groups', count: overview.value.serviceGroups, route: 'service-groups' },
        { title: 'Document types', count: overview.value.documentTypes, route: 'endpoints' },
        { title: 'Endpoints', count: overview.value.endpoints, route: 'endpoints' },
        { title: 'Redirects', count: overview.value.redirects, route: 'redirects' },
        { title: 'Business cards', count: overview.value.businessCards, route: 'business-cards' },
        { title: 'Access Points', count: overview.value.accessPoints, route: 'access-points' },
      ],
)

async function load() {
  error.value = undefined
  try {
    ;[overview.value, options.value, message.value] = await Promise.all([get<Overview>('/overview'), loadFormOptions(), get<SystemMessage>('/system-message')])
  } catch (e) {
    error.value = messageOf(e)
  }
}

onMounted(load)
reloadAfterLogin(() => error.value !== undefined, load)
</script>

<template>
  <PageHeader title="Overview">
    <RouterLink class="button primary" :to="{ name: 'new-service-group' }">New service group</RouterLink>
  </PageHeader>
  <SystemMessageBox :message="message" />
  <div v-if="application.twoFactorEnabled && session.user && !session.user.twoFactorEnabled" class="message">
    <p>Your login needs only a password. <RouterLink :to="{ name: 'account' }">Set up the two-factor login</RouterLink> to protect it.</p>
  </div>
  <div v-if="options?.smlMissing || options?.directoryMissing" class="message warning">
    <p>{{ [options.smlMissing ? 'the SML' : '', options.directoryMissing ? `the ${application.directoryName}` : ''].filter(Boolean).join(' and ').replace(/^t/, 'T') }} should be used, but is off. <RouterLink :to="{ name: 'settings' }">Open the settings</RouterLink></p>
  </div>
  <div v-if="error" class="message error" role="alert"><p>{{ error }}</p><button type="button" @click="load">Try again</button></div>
  <p v-else-if="!overview" class="loading" role="status">Loading…</p>
  <template v-else>
    <div class="figures">
      <RouterLink v-for="c in cards" :key="c.title" class="card figure" :to="{ name: c.route }"><strong>{{ c.count }}</strong> {{ c.title }}</RouterLink>
    </div>
    <dl v-if="options" class="card facts">
      <dt>Identifiers</dt><dd>{{ options.identifierType }}</dd>
      <dt>REST API</dt><dd>{{ options.restType }}</dd>
      <dt>SML</dt><dd>{{ options.smlEnabled ? 'used' : 'not used' }}</dd>
      <dt>{{ application.directoryName }}</dt><dd>{{ options.directoryEnabled ? (options.directoryAutoUpdate ? 'used, told of every change' : 'used, business cards are sent by hand') : 'not used' }}</dd>
    </dl>
  </template>
</template>
