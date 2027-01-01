import { application } from './application'
import { watchEffect } from 'vue'
import { createRouter, createWebHashHistory, type RouteRecordRaw } from 'vue-router'
import AccessPointListView from './views/AccessPointListView.vue'
import AccessPointView from './views/AccessPointView.vue'
import AccountView from './views/AccountView.vue'
import AdministrationView from './views/AdministrationView.vue'
import ApiTokenListView from './views/ApiTokenListView.vue'
import AuditView from './views/AuditView.vue'
import BulkChangeListView from './views/BulkChangeListView.vue'
import BulkChangeView from './views/BulkChangeView.vue'
import BusinessCardListView from './views/BusinessCardListView.vue'
import BusinessCardView from './views/BusinessCardView.vue'
import CertificatesView from './views/CertificatesView.vue'
import ConfigurationView from './views/ConfigurationView.vue'
import EndpointListView from './views/EndpointListView.vue'
import EndpointView from './views/EndpointView.vue'
import ExchangeView from './views/ExchangeView.vue'
import ExportListView from './views/ExportListView.vue'
import HomeView from './views/HomeView.vue'
import IdentifierNameListView from './views/IdentifierNameListView.vue'
import InboundMigrationView from './views/InboundMigrationView.vue'
import JobListView from './views/JobListView.vue'
import JobView from './views/JobView.vue'
import MigrationListView from './views/MigrationListView.vue'
import OutboundMigrationView from './views/OutboundMigrationView.vue'
import ProblemListView from './views/ProblemListView.vue'
import RedirectListView from './views/RedirectListView.vue'
import RedirectView from './views/RedirectView.vue'
import ServiceGroupListView from './views/ServiceGroupListView.vue'
import ServiceGroupView from './views/ServiceGroupView.vue'
import SettingsView from './views/SettingsView.vue'
import SmlCertificateView from './views/SmlCertificateView.vue'
import SmlComparisonListView from './views/SmlComparisonListView.vue'
import SmlComparisonView from './views/SmlComparisonView.vue'
import SmlListView from './views/SmlListView.vue'
import SmlRegistrationView from './views/SmlRegistrationView.vue'
import SmlView from './views/SmlView.vue'
import SystemMessageView from './views/SystemMessageView.vue'
import TransportProfileListView from './views/TransportProfileListView.vue'
import TransportProfileView from './views/TransportProfileView.vue'
import LoginListView from './views/LoginListView.vue'
import RoleListView from './views/RoleListView.vue'
import LogLevelView from './views/LogLevelView.vue'
import StatisticsView from './views/StatisticsView.vue'
import MailView from './views/MailView.vue'
import DatabaseView from './views/DatabaseView.vue'
import SystemInformationView from './views/SystemInformationView.vue'
import ToolsView from './views/ToolsView.vue'
import RestApiView from './views/RestApiView.vue'
import ReferenceDataView from './views/ReferenceDataView.vue'
import UserGroupListView from './views/UserGroupListView.vue'
import UserGroupView from './views/UserGroupView.vue'
import UserListView from './views/UserListView.vue'
import UserView from './views/UserView.vue'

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
  { path: '/access-points', name: 'access-points', component: AccessPointListView, meta: { title: 'Access Points', menu: 'access-points', isList: true } },
  { path: '/access-points/new', name: 'new-access-point', component: AccessPointView, meta: { title: 'New Access Point', menu: 'access-points' } },
  { path: '/access-points/edit', name: 'access-point', component: AccessPointView, meta: { title: 'Access Point', menu: 'access-points' } },
  { path: '/transport-profiles', name: 'transport-profiles', component: TransportProfileListView, meta: { title: 'Transport profiles', menu: 'administration', isList: true } },
  { path: '/transport-profiles/new', name: 'new-transport-profile', component: TransportProfileView, meta: { title: 'New transport profile', menu: 'administration' } },
  { path: '/transport-profiles/edit', name: 'transport-profile', component: TransportProfileView, meta: { title: 'Transport profile', menu: 'administration' } },
  { path: '/smls', name: 'smls', component: SmlListView, meta: { title: 'SMLs', menu: 'administration', isList: true } },
  { path: '/smls/new', name: 'new-sml', component: SmlView, meta: { title: 'New SML', menu: 'administration' } },
  { path: '/smls/edit', name: 'sml', component: SmlView, meta: { title: 'SML', menu: 'administration' } },
  { path: '/users', name: 'users', component: UserListView, meta: { title: 'Users', menu: 'administration', isList: true } },
  { path: '/users/new', name: 'new-user', component: UserView, meta: { title: 'New user', menu: 'administration' } },
  { path: '/users/edit', name: 'user', component: UserView, meta: { title: 'User', menu: 'administration' } },
  { path: '/user-groups', name: 'user-groups', component: UserGroupListView, meta: { title: 'User groups', menu: 'administration', isList: true } },
  { path: '/user-groups/new', name: 'new-user-group', component: UserGroupView, meta: { title: 'New user group', menu: 'administration' } },
  { path: '/user-groups/edit', name: 'user-group', component: UserGroupView, meta: { title: 'User group', menu: 'administration' } },
  { path: '/administration', name: 'administration', component: AdministrationView, meta: { title: 'Administration', menu: 'administration' } },
  { path: '/migrations', name: 'migrations', component: MigrationListView, meta: { title: 'Participant migrations', menu: 'administration', isList: true } },
  { path: '/migrations/outbound', name: 'new-outbound-migration', component: OutboundMigrationView, meta: { title: 'Give a participant away', menu: 'administration' } },
  { path: '/migrations/inbound', name: 'new-inbound-migration', component: InboundMigrationView, meta: { title: 'Take a participant over', menu: 'administration' } },
  { path: '/bulk-changes', name: 'bulk-changes', component: BulkChangeListView, meta: { title: 'Bulk changes', menu: 'administration', isList: true } },
  { path: '/bulk-changes/edit', name: 'bulk-change', component: BulkChangeView, meta: { title: 'Bulk change', menu: 'administration' } },
  { path: '/exchange', name: 'exchange', component: ExchangeView, meta: { title: 'Export and import', menu: 'administration' } },
  { path: '/exports', name: 'exports', component: ExportListView, meta: { title: 'Files of exports', menu: 'administration', isList: true } },
  { path: '/sml-registration', name: 'sml-registration', component: SmlRegistrationView, meta: { title: 'SML registration', menu: 'administration' } },
  { path: '/sml-certificate', name: 'sml-certificate', component: SmlCertificateView, meta: { title: 'SML certificate', menu: 'administration' } },
  { path: '/sml-comparisons', name: 'sml-comparisons', component: SmlComparisonListView, meta: { title: 'SML comparison', menu: 'administration', isList: true } },
  { path: '/sml-comparisons/view', name: 'sml-comparison', component: SmlComparisonView, meta: { title: 'Comparison with the SML', menu: 'administration' } },
  { path: '/api-tokens', name: 'api-tokens', component: ApiTokenListView, meta: { title: 'API tokens', menu: 'administration', isList: true } },
  { path: '/audit', name: 'audit', component: AuditView, meta: { title: 'Audit trail', menu: 'administration', isList: true } },
  { path: '/settings', name: 'settings', component: SettingsView, meta: { title: 'Settings', menu: 'administration' } },
  { path: '/system-message', name: 'system-message', component: SystemMessageView, meta: { title: 'System message', menu: 'administration' } },
  { path: '/jobs', name: 'jobs', component: JobListView, meta: { title: 'Jobs', menu: 'administration', isList: true } },
  { path: '/jobs/view', name: 'job', component: JobView, meta: { title: 'Job', menu: 'administration' } },
  { path: '/problems', name: 'problems', component: ProblemListView, meta: { title: 'Tasks and problems', menu: 'administration', isList: true } },
  { path: '/certificates', name: 'certificates', component: CertificatesView, meta: { title: 'Certificates', menu: 'administration' } },
  { path: '/configuration', name: 'configuration', component: ConfigurationView, meta: { title: 'Configuration', menu: 'administration' } },
  { path: '/identifier-names', name: 'identifier-names', component: IdentifierNameListView, meta: { title: 'Names of identifiers', menu: 'administration', isList: true } },
  { path: '/logins', name: 'logins', component: LoginListView, meta: { title: 'Logins', menu: 'administration', isList: true } },
  { path: '/roles', name: 'roles', component: RoleListView, meta: { title: 'Roles', menu: 'administration', isList: true } },
  { path: '/log-levels', name: 'log-levels', component: LogLevelView, meta: { title: 'Log levels', menu: 'administration' } },
  { path: '/statistics', name: 'statistics', component: StatisticsView, meta: { title: 'Statistics', menu: 'administration' } },
  { path: '/mails', name: 'mails', component: MailView, meta: { title: 'E-mails', menu: 'administration' } },
  { path: '/database', name: 'database', component: DatabaseView, meta: { title: 'Database', menu: 'administration' } },
  { path: '/system-information', name: 'system-information', component: SystemInformationView, meta: { title: 'System information', menu: 'administration' } },
  { path: '/tools', name: 'tools', component: ToolsView, meta: { title: 'Tools', menu: 'administration' } },
  { path: '/rest-api', name: 'rest-api', component: RestApiView, meta: { title: 'REST API', menu: 'administration' } },
  { path: '/reference-data', name: 'reference-data', component: ReferenceDataView, meta: { title: 'Countries, currencies, languages and time zones', menu: 'administration' } },
  { path: '/account', name: 'account', component: AccountView, meta: { title: 'My account', menu: 'account' } },
  { path: '/:path(.*)*', redirect: '/' },
]

// the hash keeps the address of the page out of the requests: the server has one page
export const router = createRouter({
  history: createWebHashHistory(),
  routes,
  scrollBehavior: (to, from, saved) => saved ?? (to.name === from.name && to.meta.isList ? false : { top: 0 }),
})

// the name is known only after the first page
watchEffect(() => {
  const { title } = router.currentRoute.value.meta
  if (title) {
    document.title = `${title} – ${application.name} administration`
  }
})
