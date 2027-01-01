<script setup lang="ts">
import { shallowRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { download, get, type SmlComparison } from '../api'
import RecordPage from '../components/RecordPage.vue'
import RepairCard from '../components/RepairCard.vue'
import { formatDuration, formatTime } from '../text'
import { attempt, notify } from '../ui'

const route = useRoute()
const router = useRouter()
const id = String(route.query.id ?? '')
const path = '/sml/comparisons/' + encodeURIComponent(id)
const comparison = shallowRef<SmlComparison>()
const load = async () => (comparison.value = await get<SmlComparison>(path))

function onStarted() {
  notify('The repair is running in the background.')
  void router.push({ name: 'sml-comparisons' })
}
</script>

<template>
  <RecordPage title="Comparison with the SML" :subtitle="formatTime(comparison?.job.start)" :load="load">
    <template #commands>
      <RouterLink class="button" :to="{ name: 'sml-comparisons' }">All comparisons</RouterLink>
      <button v-if="comparison?.summary" type="button" @click="attempt(() => download(path + '/report'))">Download the report</button>
    </template>
    <template v-if="comparison">
      <p v-if="comparison.failure !== null" class="message error">{{ comparison.failure }}</p>
      <template v-if="comparison.summary">
        <p v-if="comparison.summary.areAllLocalParticipantsMissing" class="message warning">
          The SML has none of the service groups. This is what it looks like when the SMP was removed from the SML and registered again, which deletes all its participants.
        </p>
        <dl class="card facts">
          <dt>SML</dt><dd>{{ comparison.summary.smlId }}</dd>
          <dt>ID of this SMP</dt><dd>{{ comparison.summary.smpId }}</dd>
          <dt>Participants in the SML</dt><dd>{{ comparison.summary.smlParticipantCount }}</dd>
          <dt>Service groups</dt><dd>{{ comparison.summary.localParticipantCount }}</dd>
          <dt>Duration</dt><dd>{{ formatDuration(comparison.job.start, comparison.job.end) }}</dd>
          <dt>User</dt><dd>{{ comparison.job.userName ?? 'deleted user' }}</dd>
        </dl>
        <RepairCard
          :comparison-id="id" :title="`Missing in the SML: ${comparison.summary.missingInSmlCount}`"
          :actions="[{ action: 'registerMissing', label: 'Register in the SML', question: 'They are registered in the SML for this SMP.' }]" @started="onStarted" />
        <RepairCard
          :comparison-id="id" :title="`Only in the SML: ${comparison.summary.orphansInSmlCount}`"
          :actions="[
            { action: 'createLocally', label: 'Create service groups', question: 'Each gets an empty service group here, which belongs to you.' },
            { action: 'removeOrphans', label: 'Remove from the SML', question: 'Nobody finds them any more, and another SMP can register them. This can not always be undone.', isDangerous: true },
          ]"
          @started="onStarted" />
      </template>
    </template>
  </RecordPage>
</template>
