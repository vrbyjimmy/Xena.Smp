<script setup lang="ts">
import { application } from '../application'
import { computed } from 'vue'
import PageHeader from '../components/PageHeader.vue'
import { session } from '../session'

interface Entry {
  route: string
  title: string
  text: string
  isForAdministrators?: boolean
  /** Switched off by the configuration. */
  isOff?: () => boolean
}

const groups: { title: string; entries: Entry[] }[] = [
  {
    title: 'Data',
    entries: [
      { route: 'migrations', title: 'Participant migrations', text: 'Give participants to another SMP, or take them over from one.' },
      { route: 'bulk-changes', title: 'Bulk changes', text: 'Replace a URL, a certificate, a validity or an owner everywhere at once.', isForAdministrators: true },
      { route: 'exchange', title: 'Export and import', text: 'Service groups with everything of them, as an XML file.' },
      { route: 'transport-profiles', title: 'Transport profiles', text: 'The protocols that endpoints can have.' },
      { route: 'identifier-names', title: 'Names of identifiers', text: 'The readable names of document types and processes.' },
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
      { route: 'roles', title: 'Roles', text: 'What the roles allow, and which user groups have them.', isForAdministrators: true },
      { route: 'logins', title: 'Logins', text: 'Who is logged in now, and from where.', isForAdministrators: true, isOff: () => !application.showSessions },
      { route: 'api-tokens', title: 'API tokens', text: 'The tokens of all users for the REST API.', isForAdministrators: true },
      { route: 'audit', title: 'Audit trail', text: 'Who changed what, and when.', isForAdministrators: true },
    ],
  },
  {
    title: 'System',
    entries: [
      { route: 'problems', title: 'Tasks and problems', text: 'What is wrong with the setup, the certificates and the endpoints.', isForAdministrators: true },
      { route: 'settings', title: 'Settings', text: `The SML, the ${application.directoryName} and the REST API.` },
      { route: 'certificates', title: 'Certificates', text: 'The certificate of this SMP, and the authorities it trusts.', isForAdministrators: true },
      { route: 'configuration', title: 'Configuration', text: 'The values this server was started with, and where they come from.', isForAdministrators: true },
      { route: 'system-message', title: 'System message', text: 'A text for everybody on the first page and at the login.', isForAdministrators: true },
      { route: 'jobs', title: 'Jobs', text: 'The results of what ran in the background.', isForAdministrators: true },
    ],
  },
  {
    title: 'Server',
    entries: [
      { route: 'statistics', title: 'Statistics', text: 'How many requests this server has answered, and how fast.', isForAdministrators: true },
      { route: 'log-levels', title: 'Log levels', text: 'How much the servers write to their logs.', isForAdministrators: true },
      { route: 'mails', title: 'E-mails', text: 'The errors that are sent by e-mail.', isForAdministrators: true },
      { route: 'database', title: 'Database', text: 'Its version, its size and its migrations.', isForAdministrators: true },
      { route: 'system-information', title: 'System information', text: 'The process, the machine, the libraries and the environment.', isForAdministrators: true },
      { route: 'tools', title: 'Tools', text: 'Base64, and what this server can reach.', isForAdministrators: true },
    ],
  },
  {
    title: 'For reference',
    entries: [
      { route: 'rest-api', title: 'REST API', text: 'The calls for programs.' },
      { route: 'reference-data', title: 'Countries, currencies, languages and time zones', text: 'Their codes and names.' },
    ],
  },
]
const visible = computed(() =>
  groups.map((g) => ({ ...g, entries: g.entries.filter((e) => (!e.isForAdministrators || session.user?.isAdministrator) && !e.isOff?.()) })).filter((g) => g.entries.length > 0),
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
