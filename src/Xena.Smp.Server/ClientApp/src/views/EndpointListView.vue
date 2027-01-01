<script setup lang="ts">
import { useTemplateRef } from 'vue'
import ListPage from '../components/ListPage.vue'
import ServiceInformationCard from '../components/ServiceInformationCard.vue'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
</script>

<template>
  <ListPage ref="list" title="Endpoints" path="/endpoints" search-label="Search by service group or document type" empty="There is no endpoint yet.">
    <template #commands><RouterLink class="button primary" :to="{ name: 'new-endpoint' }">New endpoint</RouterLink></template>
    <template #default="{ items }">
      <ServiceInformationCard v-for="s in items" :key="s.serviceGroupId + ' ' + s.documentType.id" :information="s" show-service-group @deleted="list?.load()" />
    </template>
  </ListPage>
</template>
