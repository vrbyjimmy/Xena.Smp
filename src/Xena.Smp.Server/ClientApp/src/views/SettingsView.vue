<script setup lang="ts">
import { ref } from 'vue'
import { call, get, type Settings, type Sml } from '../api'
import { application } from '../application'
import FieldRow from '../components/FieldRow.vue'
import FormPage from '../components/FormPage.vue'
import { useModel } from '../form'
import { notify } from '../ui'

const { model, isChanged, set } = useModel<Settings>({
  version: '', restWritableApiDisabled: false, directoryIntegrationRequired: false, directoryIntegrationEnabled: false, directoryIntegrationAutoUpdate: false, directoryHostName: null,
  smlRequired: false, smlEnabled: false, smlInfoId: null, extendedHelpEnabled: false,
})
const smls = ref<Sml[]>([])

async function load() {
  const [settings, all] = await Promise.all([get<Settings>('/settings'), get<Sml[]>('/smls')])
  smls.value = all
  set(settings)
}

async function save() {
  set(await call<Settings>('PUT', '/settings', undefined, model.value))
  notify('The settings were saved.')
}
</script>

<template>
  <FormPage title="Settings" :load="load" :save="save" :is-changed="isChanged">
    <section class="card">
      <h2>REST API</h2>
      <FieldRow v-slot="{ field }" label="Changes" name="restWritableApiDisabled">
        <label class="check"><input v-bind="field" v-model="model.restWritableApiDisabled" type="checkbox" /> Refuse all changes by the REST API</label>
      </FieldRow>
    </section>
    <section class="card">
      <h2>SML</h2>
      <FieldRow v-slot="{ field }" label="Use" name="smlEnabled" help="It needs the keystore and the ID of this SMP in the configuration.">
        <label class="check"><input v-bind="field" v-model="model.smlEnabled" type="checkbox" /> Register service groups in the SML</label>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="SML" name="smlInfoId" :required="model.smlEnabled">
        <select v-bind="field" v-model="model.smlInfoId">
          <option :value="null">none</option>
          <option v-if="model.smlInfoId !== null && !smls.some((s) => s.id === model.smlInfoId)" :value="model.smlInfoId">{{ model.smlInfoId }}</option>
          <option v-for="s in smls" :key="s.id" :value="s.id">{{ s.displayName }}{{ s.isDeprecated ? ' (deprecated)' : '' }}</option>
        </select>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Needed" name="smlRequired">
        <label class="check"><input v-bind="field" v-model="model.smlRequired" type="checkbox" /> Warn when the SML is not used</label>
      </FieldRow>
    </section>
    <section class="card">
      <h2>{{ application.directoryName }}</h2>
      <FieldRow v-slot="{ field }" label="Use" name="directoryIntegrationEnabled">
        <label class="check"><input v-bind="field" v-model="model.directoryIntegrationEnabled" type="checkbox" /> Publish business cards in the {{ application.directoryName }}</label>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Changes" name="directoryIntegrationAutoUpdate">
        <label class="check"><input v-bind="field" v-model="model.directoryIntegrationAutoUpdate" type="checkbox" /> Tell the Directory of every change at once</label>
      </FieldRow>
      <FieldRow v-slot="{ field }" label="URL" name="directoryHostName" :required="model.directoryIntegrationEnabled">
        <input v-bind="field" v-model="model.directoryHostName" type="url" placeholder="https://directory.peppol.eu" />
      </FieldRow>
      <FieldRow v-slot="{ field }" label="Needed" name="directoryIntegrationRequired">
        <label class="check"><input v-bind="field" v-model="model.directoryIntegrationRequired" type="checkbox" /> Warn when the Directory is not used</label>
      </FieldRow>
    </section>
    <section class="card">
      <h2>Pages</h2>
      <FieldRow v-slot="{ field }" label="Help" name="extendedHelpEnabled">
        <label class="check"><input v-bind="field" v-model="model.extendedHelpEnabled" type="checkbox" /> Open the help of the pages for users who have not opened or closed it yet</label>
      </FieldRow>
    </section>
  </FormPage>
</template>
