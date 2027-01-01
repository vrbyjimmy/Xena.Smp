<script setup lang="ts">
import PageHeader from '../components/PageHeader.vue'
import { management, queries } from '../restApi'

const groups = [{ title: 'Queries', calls: queries }, { title: 'Management', calls: management }]
</script>

<template>
  <PageHeader title="REST API" />
  <p>The addresses are below that of this server. The management calls need a login: an API token (<code>Authorization: Bearer …</code>, made in <RouterLink :to="{ name: 'account' }">My account</RouterLink>), or the user name and the password by Basic authentication, if the configuration allows it. Encode the identifiers in an address: <code>%3A</code> for a colon, <code>%23</code> for a hash.</p>
  <template v-for="g in groups" :key="g.title">
    <div class="section-header"><h2>{{ g.title }}</h2></div>
    <table class="list card">
      <thead><tr><th>Calls</th><th>Who</th></tr></thead>
      <tbody><tr v-for="c in g.calls" :key="c.calls"><td data-label="Calls">{{ c.calls }}</td><td data-label="Who">{{ c.who }}</td></tr></tbody>
    </table>
  </template>
</template>
