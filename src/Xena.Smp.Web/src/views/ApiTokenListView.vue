<script setup lang="ts">
import { useTemplateRef } from 'vue'
import ListPage from '../components/ListPage.vue'
import TokenTable from '../components/TokenTable.vue'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
</script>

<template>
  <ListPage ref="list" title="API tokens" path="/api-tokens" empty="There is no API token yet. The page of a user makes one.">
    <template #commands><RouterLink class="button" :to="{ name: 'users' }">Users</RouterLink></template>
    <template #default="{ items }"><TokenTable :tokens="items" show-user @changed="list?.load()" /></template>
  </ListPage>
</template>
