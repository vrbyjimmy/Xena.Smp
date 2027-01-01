<script setup lang="ts">
import { useTemplateRef } from 'vue'
import { call } from '../api'
import JobTable from '../components/JobTable.vue'
import ListPage from '../components/ListPage.vue'
import { useRunning } from '../running'
import { attempt } from '../ui'

const list = useTemplateRef<{ load: () => Promise<void> }>('list')
const { isRunning, started } = useRunning('sml', () => list.value?.load())

async function start() {
  if (await attempt(() => call('POST', '/sml/comparisons'))) {
    await started()
  }
}
</script>

<template>
  <ListPage ref="list" title="SML comparison" path="/sml/comparisons" empty="The service groups were not compared with the SML yet.">
    <template #commands><button type="button" class="primary" :disabled="isRunning" @click="start">{{ isRunning ? 'Running…' : 'Compare now' }}</button></template>
    <template #above><p v-if="isRunning" class="message" role="status">A comparison or a repair is running. Its result appears here when it is done.</p></template>
    <template #default="{ items }"><JobTable :jobs="items" /></template>
  </ListPage>
</template>
