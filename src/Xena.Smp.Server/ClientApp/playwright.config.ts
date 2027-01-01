import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { defineConfig } from '@playwright/test'
import { adminName, password } from './e2e/helpers'

// The built web application and the built server on a database of their own, over HTTPS as deployed.
const port = 5443
const server = fileURLToPath(new URL('../', import.meta.url))
const temporary = fileURLToPath(new URL('./test-results/server/', import.meta.url))
const configuration = process.env.XENA_SMP_CONFIGURATION ?? 'Debug'
const database = process.env.XENA_SMP_TEST_PGBOUNCER ?? 'Host=localhost;Port=6432;Username=postgres;Password=postgres'
const [certificate, key] = [temporary + 'certificate.pem', temporary + 'key.pem']
if (!existsSync(certificate)) {
  mkdirSync(temporary, { recursive: true })
  execFileSync('openssl', ['req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '30', '-subj', '/CN=localhost', '-addext', 'subjectAltName=DNS:localhost', '-keyout', key, '-out', certificate], { stdio: 'ignore' })
}

const logo = temporary + 'logo.svg'
writeFileSync(logo, '<svg xmlns="http://www.w3.org/2000/svg" width="130" height="24" viewBox="0 0 130 24"><path fill="#064893" d="M0 0h24v24H0zM30 6h100v12H30z"/></svg>')

export default defineConfig({
  testDir: './e2e',
  outputDir: './test-results/tests',
  timeout: 60_000,
  workers: 2,
  reporter: [['list']],
  use: { baseURL: `https://localhost:${port}/admin/`, ignoreHTTPSErrors: true, screenshot: 'only-on-failure' },
  projects: [
    { name: 'desktop', use: { viewport: { width: 1280, height: 800 } } },
    { name: 'phone', use: { viewport: { width: 360, height: 740 }, hasTouch: true, isMobile: true } },
  ],
  webServer: {
    command: `dotnet bin/${configuration}/net11.0/Xena.Smp.Server.dll`,
    cwd: server,
    url: `https://localhost:${port}/ping`,
    ignoreHTTPSErrors: true,
    timeout: 60_000,
    env: {
      ConnectionStrings__Smp: `${database};Database=xena_smp_e2e`,
      Kestrel__Endpoints__Https__Url: `https://localhost:${port}`,
      Kestrel__Endpoints__Https__Certificate__Path: certificate,
      Kestrel__Endpoints__Https__Certificate__KeyPath: key,
      Smp__InitialAdministrator__UserName: adminName,
      Smp__InitialAdministrator__Password: password,
      Smp__Administration__LoginAttemptsPerMinute: '1000',
      Smp__Appearance__ApplicationName: 'Our own SMP',
      Smp__Appearance__LogoPath: logo,
      Smp__Appearance__ImprintText: 'The operator of this test',
      Smp__Appearance__ImprintUrl: 'https://example.org/imprint',
      Smp__Settings__DirectoryIntegrationEnabled: 'false',
    },
  },
})
