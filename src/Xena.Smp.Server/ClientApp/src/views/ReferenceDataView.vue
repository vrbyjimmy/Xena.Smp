<script setup lang="ts">
import { computed, ref } from 'vue'
import PageHeader from '../components/PageHeader.vue'
import { readReferenceData, type ReferenceKind } from '../referenceData'

const kind = ref<ReferenceKind>('countries')
const search = ref('')
const all = computed(() => readReferenceData(kind.value))
const found = computed(() => all.value.filter((e) => `${e.code} ${e.name}`.toLowerCase().includes(search.value.trim().toLowerCase())))
</script>

<template>
  <PageHeader title="Countries, currencies, languages and time zones" :subtitle="`${found.length} of ${all.length}`">
    <label class="filter">List <select v-model="kind"><option value="countries">countries</option><option value="currencies">currencies</option><option value="languages">languages</option><option value="time-zones">time zones</option></select></label>
    <input v-model="search" type="search" class="search-field" aria-label="Search by code or name" placeholder="Search by code or name" />
  </PageHeader>
  <p v-if="found.length === 0" class="empty">Nothing was found.</p>
  <table v-else class="list card">
    <thead><tr><th>Code</th><th>Name</th></tr></thead>
    <tbody><tr v-for="e in found" :key="e.code"><td data-label="Code">{{ e.code }}</td><td data-label="Name">{{ e.name }}</td></tr></tbody>
  </table>
</template>
