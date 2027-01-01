<script setup lang="ts">
import { shallowRef } from 'vue'
import { call, get, type CertificateStore } from '../api'
import { application } from '../application'
import CertificateInfo from '../components/CertificateInfo.vue'
import RecordPage from '../components/RecordPage.vue'
import { attempt, notify } from '../ui'

const stores = shallowRef<CertificateStore[]>([])
const load = async () => (stores.value = await get<CertificateStore[]>('/certificates'))
const titles: Record<CertificateStore['kind'], { title: string; missing: string }> = {
  keystore: { title: 'Certificate of this SMP', missing: 'No keystore is configured (Smp:Keystore:Path), so the responses can not be signed.' },
  truststore: { title: 'Trusted authorities', missing: 'None are configured (Smp:Truststore:Path): those of the operating system are trusted.' },
  'directory-keystore': { title: `Certificate for the ${application.directoryName}`, missing: 'None is configured (Smp:Directory:Keystore:Path): that of this SMP is used.' },
  'directory-truststore': { title: `Trusted authorities for the ${application.directoryName}`, missing: 'None are configured (Smp:Directory:Truststore:Path): those above are trusted.' },
}

async function reload() {
  if (await attempt(async () => (stores.value = await call<CertificateStore[]>('POST', '/certificates/reload')))) {
    notify('This server has read the files again. The other ones do it within a minute after a file has changed.')
  }
}
</script>

<template>
  <RecordPage title="Certificates" :load="load">
    <template #commands><button type="button" @click="reload">Read the files again</button></template>
    <section v-for="s in stores" :key="s.kind" class="card" :aria-labelledby="s.kind">
      <h2 :id="s.kind">{{ titles[s.kind].title }}</h2>
      <p v-if="!s.path">{{ titles[s.kind].missing }}</p>
      <dl v-else class="facts">
        <dt>File</dt><dd>{{ s.path }}</dd>
        <template v-if="s.authority"><dt>Authority</dt><dd>{{ s.authority.name }} <span v-if="s.authority.isDeprecated" class="badge warning">not to be used any more</span></dd></template>
        <dt>Certificates</dt>
        <dd>{{ s.certificates.length }} <span v-if="s.expectedChainLength && s.certificates.length < s.expectedChainLength" class="badge warning">{{ s.expectedChainLength }} are expected</span></dd>
      </dl>
      <p v-if="s.error" class="message error" role="alert">{{ s.error }}</p>
      <CertificateInfo v-for="(c, i) in s.certificates" :key="i" :certificate="c" />
    </section>
  </RecordPage>
</template>
