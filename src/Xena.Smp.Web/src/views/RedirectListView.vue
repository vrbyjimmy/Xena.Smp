<script setup lang="ts">
import { useTemplateRef } from 'vue'
import ListPage from '../components/ListPage.vue'
import RedirectTable from '../components/RedirectTable.vue'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
</script>

<template>
  <ListPage ref="list" title="Redirects" path="/redirects" search-label="Search by service group, document type or URL" empty="There is no redirect to another SMP.">
    <template #commands><RouterLink class="button primary" :to="{ name: 'new-redirect' }">New redirect</RouterLink></template>
    <template #default="{ items }"><RedirectTable :redirects="items" show-service-group @deleted="list?.load()" /></template>
  </ListPage>
</template>
