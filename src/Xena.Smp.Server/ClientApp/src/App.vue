<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { application, loadApplication } from './application'
import NoticeList from './components/NoticeList.vue'
import QuestionDialog from './components/QuestionDialog.vue'
import { keepAlive, loadSession, logOut, session } from './session'
import { ask, attempt, messageOf } from './ui'
import LoginView from './views/LoginView.vue'

const menu = [
  { name: 'home', title: 'Overview' },
  { name: 'service-groups', title: 'Service groups' },
  { name: 'endpoints', title: 'Endpoints' },
  { name: 'redirects', title: 'Redirects' },
  { name: 'business-cards', title: 'Business cards' },
  { name: 'access-points', title: 'Access Points' },
  { name: 'administration', title: 'Administration' },
]
const route = useRoute()
const isMenuOpen = ref(false)
const error = ref<string>()

async function start() {
  error.value = undefined
  try {
    await Promise.all([loadSession(), loadApplication()])
  } catch (e) {
    error.value = messageOf(e)
  }
}

async function onLogOut() {
  if (await ask({ title: 'Log out?', text: 'Your logins in other browsers go on. Changes that are not saved here are lost.', action: 'Log out' })) {
    await attempt(logOut)
  }
}

watch(() => route.fullPath, () => {
  isMenuOpen.value = false
  keepAlive()
})
onMounted(() => {
  void start()
  for (const event of ['pointerdown', 'keydown'] as const) {
    window.addEventListener(event, keepAlive, { passive: true })
  }
})
</script>

<template>
  <div v-if="error && !session.user" class="message error start" role="alert">
    <p>{{ error }}</p>
    <button type="button" @click="start">Try again</button>
  </div>
  <template v-else-if="session.loaded">
    <!-- below the login form when the login has ended: what was entered stays -->
    <div v-if="session.user || session.ended" class="app" :inert="!session.user" :class="{ covered: !session.user }">
      <div class="top">
        <span class="brand"><img v-if="application.logo" :src="application.logo" alt="" />{{ application.name }}</span>
        <button type="button" class="menu-button" :aria-expanded="isMenuOpen" aria-controls="menu" @click="isMenuOpen = !isMenuOpen">Menu</button>
        <nav id="menu" aria-label="Main menu" :class="{ open: isMenuOpen }">
          <RouterLink v-for="m in menu" :key="m.name" :to="{ name: m.name }" :class="{ current: route.meta.menu === m.name }">{{ m.title }}</RouterLink>
          <span class="user">
            <RouterLink :to="{ name: 'account' }" :class="{ current: route.meta.menu === 'account' }">{{ session.user?.userName ?? 'My account' }}</RouterLink>
            <button type="button" @click="onLogOut">Log out</button>
          </span>
        </nav>
      </div>
      <p v-if="application.isTest" class="test-banner">This is a test system.</p>
      <main>
        <p v-if="application.isHrEDelivery && /^sml|sml$|migration/.test(String(route.name))" class="message warning">This SMP is configured for the Croatian eDelivery. Its central register does not seem to offer these functions of an SML: calls may fail with strange errors.</p>
        <RouterView v-slot="{ Component, route: r }">
          <component :is="Component" :key="r.meta.isList ? String(r.name) : r.fullPath" />
        </RouterView>
      </main>
      <footer class="imprint">
        <p v-if="application.imprintText">Imprint: <a v-if="application.imprintUrl" :href="application.imprintUrl" :target="application.imprintInNewTab ? '_blank' : undefined" rel="noopener noreferrer">{{ application.imprintText }}</a><template v-else>{{ application.imprintText }}</template></p>
        <p>{{ application.name }} {{ application.version }}<template v-if="application.build"> (build {{ application.build }})</template></p>
      </footer>
    </div>
    <LoginView v-if="!session.user" />
  </template>
  <QuestionDialog />
  <NoticeList />
</template>
