<script setup lang="ts">
import { computed } from 'vue'
import PageHeader from '../components/PageHeader.vue'
import { session } from '../session'

interface Entry {
  route: string
  title: string
  text: string
  isForAdministrators?: boolean
}

const groups: { title: string; entries: Entry[] }[] = [
  {
    title: 'Data',
    entries: [
      { route: 'migrations', title: 'Participant migrations', text: 'Give participants to another SMP, or take them over from one.' },
      { route: 'bulk-changes', title: 'Bulk changes', text: 'Replace a URL, a certificate, a validity or an owner everywhere at once.', isForAdministrators: true },
      { route: 'exchange', title: 'Export and import', text: 'Service groups with everything of them, as an XML file.' },
      { route: 'transport-profiles', title: 'Transport profiles', text: 'The protocols that endpoints can have.' },
    ],
  },
  {
    title: 'SML',
    entries: [
      { route: 'smls', title: 'SMLs', text: 'The Service Metadata Locators this SMP can use.' },
      { route: 'sml-registration', title: 'SML registration', text: 'Register this SMP in the SML, or change its address.', isForAdministrators: true },
      { route: 'sml-certificate', title: 'SML certificate', text: 'Announce the next certificate of this SMP to the SML.', isForAdministrators: true },
      { route: 'sml-comparisons', title: 'SML comparison', text: 'Compare the service groups with the participants in the SML, and repair the differences.', isForAdministrators: true },
    ],
  },
  {
    title: 'Security',
    entries: [
      { route: 'users', title: 'Users', text: 'Who may log in, and with which rights.', isForAdministrators: true },
      { route: 'user-groups', title: 'User groups', text: 'The groups that give their roles to their users.', isForAdministrators: true },
      { route: 'api-tokens', title: 'API tokens', text: 'The tokens of all users for the REST API.', isForAdministrators: true },
      { route: 'audit', title: 'Audit trail', text: 'Who changed what, and when.', isForAdministrators: true },
    ],
  },
  {
    title: 'System',
    entries: [
      { route: 'settings', title: 'Settings', text: 'The SML, the Peppol Directory and the REST API.' },
      { route: 'system-message', title: 'System message', text: 'A text for everybody on the first page and at the login.', isForAdministrators: true },
      { route: 'jobs', title: 'Jobs', text: 'The results of what ran in the background.', isForAdministrators: true },
    ],
  },
]
const visible = computed(() =>
  groups.map((g) => ({ ...g, entries: g.entries.filter((e) => !e.isForAdministrators || session.user?.isAdministrator) })).filter((g) => g.entries.length > 0),
)
</script>

<template>
  <PageHeader title="Administration" />
  <template v-for="g in visible" :key="g.title">
    <div class="section-header"><h2>{{ g.title }}</h2></div>
    <div class="links">
      <RouterLink v-for="e in g.entries" :key="e.route" class="card" :to="{ name: e.route }"><strong>{{ e.title }}</strong>{{ e.text }}</RouterLink>
    </div>
  </template>
</template>
