<script setup lang="ts">
import { application } from '../application'
import Base64Card from '../components/Base64Card.vue'
import HttpToolCard from '../components/HttpToolCard.vue'
import PageHeader from '../components/PageHeader.vue'
import PortToolCard from '../components/PortToolCard.vue'
</script>

<template>
  <PageHeader title="Tools" />
  <Base64Card />
  <template v-if="application.networkTools">
    <HttpToolCard />
    <PortToolCard />
  </template>
</template>
