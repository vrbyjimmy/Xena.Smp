import { reactive } from 'vue'
import { get, type Application } from './api'

// The name and the looks of the application, and which of its functions the configuration leaves on. The same for all users.

export const application = reactive<Application>({
  name: 'Xena.Smp',
  version: '',
  build: null,
  isTest: false,
  logo: null,
  imprintText: null,
  imprintUrl: null,
  imprintInNewTab: false,
  directoryName: 'Peppol Directory',
  twoFactorEnabled: true,
  showExtensions: false,
  systemMessageMarkdown: true,
  isHrEDelivery: false,
  showSessions: true,
  networkTools: true,
})

export async function loadApplication(): Promise<void> {
  Object.assign(application, await get<Application>('/application'))
  // the page may have been opened before its name was known
  document.title = document.title.replace('Xena.Smp administration', () => application.name + ' administration')
}
