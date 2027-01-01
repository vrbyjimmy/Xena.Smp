<script setup lang="ts">
import { ref } from 'vue'
import type { FormOptions } from '../api'
import DnsResult from '../components/DnsResult.vue'
import ListPage from '../components/ListPage.vue'
import { useDnsCheck } from '../dns'
import { useExtra } from '../form'
import { businessCardLink, serviceGroupLink } from '../links'
import { loadFormOptions } from '../options'
import { plural } from '../text'

const options = ref<FormOptions>()
const { results, isChecking, check } = useDnsCheck()
useExtra(async () => (options.value = await loadFormOptions()))
</script>

<template>
  <ListPage title="Service groups" path="/service-groups" search-label="Search by participant ID" empty="There is no service group yet.">
    <template #commands="{ items }">
      <button v-if="options?.smlEnabled && items.length > 0" type="button" :disabled="isChecking" @click="check(items.map((g) => g.participant.id))">Check the DNS</button>
      <RouterLink class="button primary" :to="{ name: 'new-service-group' }">New service group</RouterLink>
    </template>
    <template #default="{ items }">
      <table class="list card">
        <thead><tr><th>Participant ID</th><th>Business card</th><th>Owner</th><th>Endpoints</th><th>Further data</th></tr></thead>
        <tbody>
          <tr v-for="g in items" :key="g.participant.id">
            <td data-label="Participant ID"><RouterLink :to="serviceGroupLink(g.participant.id)">{{ g.participant.id }}</RouterLink><DnsResult class="line" changeable :check="results.get(g.participant.id)" /></td>
            <td data-label="Business card">
              <RouterLink v-if="g.businessCardName !== null" :to="businessCardLink(g.participant.id)">{{ g.businessCardName || 'without a name' }}</RouterLink>
              <template v-else>–</template>
            </td>
            <td data-label="Owner">{{ g.ownerName ?? 'deleted user' }}</td>
            <td data-label="Endpoints">{{ g.endpointCount === 0 ? '–' : `${plural(g.endpointCount, 'endpoint')} for ${plural(g.documentTypeCount, 'document type')}` }}</td>
            <td data-label="Further data">{{ [g.hasExtension ? 'extension' : '', g.customPropertyCount > 0 ? plural(g.customPropertyCount, 'custom property', 'custom properties') : ''].filter(Boolean).join(', ') || '–' }}<pre v-if="g.extension" class="code">{{ g.extension }}</pre></td>
          </tr>
        </tbody>
      </table>
    </template>
  </ListPage>
</template>
