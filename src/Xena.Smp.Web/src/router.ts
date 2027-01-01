import { createRouter, createWebHashHistory, type RouteRecordRaw } from 'vue-router'
import AccountView from './views/AccountView.vue'
import BusinessCardListView from './views/BusinessCardListView.vue'
import BusinessCardView from './views/BusinessCardView.vue'
import EndpointListView from './views/EndpointListView.vue'
import EndpointView from './views/EndpointView.vue'
import HomeView from './views/HomeView.vue'
import RedirectListView from './views/RedirectListView.vue'
import RedirectView from './views/RedirectView.vue'
import ServiceGroupListView from './views/ServiceGroupListView.vue'
import ServiceGroupView from './views/ServiceGroupView.vue'

declare module 'vue-router' {
  interface RouteMeta {
    title: string
    /** The entry of the menu it belongs to. */
    menu?: string
    /** Keeps the page when only its query changes. */
    isList?: boolean
  }
}

export const routes: RouteRecordRaw[] = [
  { path: '/', name: 'home', component: HomeView, meta: { title: 'Overview', menu: 'home' } },
  { path: '/service-groups', name: 'service-groups', component: ServiceGroupListView, meta: { title: 'Service groups', menu: 'service-groups', isList: true } },
  { path: '/service-groups/new', name: 'new-service-group', component: ServiceGroupView, meta: { title: 'New service group', menu: 'service-groups' } },
  { path: '/service-groups/edit', name: 'service-group', component: ServiceGroupView, meta: { title: 'Service group', menu: 'service-groups' } },
  { path: '/endpoints', name: 'endpoints', component: EndpointListView, meta: { title: 'Endpoints', menu: 'endpoints', isList: true } },
  { path: '/endpoints/new', name: 'new-endpoint', component: EndpointView, meta: { title: 'New endpoint', menu: 'endpoints' } },
  { path: '/endpoints/edit', name: 'endpoint', component: EndpointView, meta: { title: 'Endpoint', menu: 'endpoints' } },
  { path: '/redirects', name: 'redirects', component: RedirectListView, meta: { title: 'Redirects', menu: 'redirects', isList: true } },
  { path: '/redirects/new', name: 'new-redirect', component: RedirectView, meta: { title: 'New redirect', menu: 'redirects' } },
  { path: '/redirects/edit', name: 'redirect', component: RedirectView, meta: { title: 'Redirect', menu: 'redirects' } },
  { path: '/business-cards', name: 'business-cards', component: BusinessCardListView, meta: { title: 'Business cards', menu: 'business-cards', isList: true } },
  { path: '/business-cards/new', name: 'new-business-card', component: BusinessCardView, meta: { title: 'New business card', menu: 'business-cards' } },
  { path: '/business-cards/edit', name: 'business-card', component: BusinessCardView, meta: { title: 'Business card', menu: 'business-cards' } },
  { path: '/account', name: 'account', component: AccountView, meta: { title: 'My account', menu: 'account' } },
  { path: '/:path(.*)*', redirect: '/' },
]

// the hash keeps the address of the page out of the requests: the server has one page
export const router = createRouter({
  history: createWebHashHistory(),
  routes,
  scrollBehavior: (to, from, saved) => saved ?? (to.name === from.name && to.meta.isList ? false : { top: 0 }),
})

router.afterEach((to) => {
  document.title = `${to.meta.title} – Xena.Smp administration`
})
