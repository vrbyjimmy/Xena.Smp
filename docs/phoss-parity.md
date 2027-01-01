# Xena.Smp compared with phoss-SMP

Everything that [phoss-SMP](https://github.com/phax/phoss-smp) can do can be done with Xena.Smp too. This list goes through its pages, REST calls and settings (8.9.0-SNAPSHOT of 23 December 2026) and says where each is in Xena.Smp, and for the few without a counterpart why.

## Pages of the administration

| phoss-SMP | Xena.Smp |
| --- | --- |
| Service Groups: create, edit, copy, delete, with or without the SML | Service groups |
| Service Groups: check the DNS, register in and unregister from the SML | "Check the DNS" in the list and on the page of a service group, with the buttons for the SML |
| Service Groups: change the owner of many | Bulk changes, "owner" |
| Service Groups: export, exported data, import | Export and import, Files of exports; both run in the background |
| Service Groups: migrate to another SMP, migrate to this SMP | Participant migrations |
| Endpoints: list, tree | Endpoints; by document type and process on the page of a service group |
| Endpoints: bulk change of URL, technical contact, certificate, validity | Bulk changes |
| Redirects | Redirects |
| Business Cards, with the push of one and of all to the Directory | Business cards |
| Access Points (only in the [fork](https://github.com/vrbyjimmy/phoss-smp)) | Access Points |
| Transport Profiles, with "ensure all default transport profiles" | Transport profiles, "Add the predefined ones" |
| SML configuration | SMLs |
| SML: register, update, unregister the SMP | SML registration |
| SML: certificate update | SML certificate |
| SML: reconcile participants, repair differences | SML comparison |
| SMP Settings | Settings |
| SMP Configuration | Configuration: the values too, without the secrets. A change needs a restart; phoss-SMP reads some of its values again without one. |
| Global settings, configuration files | Configuration |
| Identifier mappings | Names of identifiers |
| Certificate information, reload of keystore and truststore | Certificates; changed files are read by themselves as well |
| Tasks/Problems | Tasks and problems |
| Two-factor authentication, own and of all users | My account; the page of a user |
| Change password | My account |
| Users, user groups, roles, user tokens | Users, User groups, Roles, API tokens |
| System message | System message |
| Audit | Audit trail |
| Login information and sessions, with their end | Logins |
| Statistics, scheduler | Statistics |
| Long running jobs | Jobs |
| Log levels | Log levels: for all nodes, and kept after a restart |
| Failed mails, test mail, SMTP settings | E-mails; the mail server is in the configuration |
| System migrations | Database |
| Environment variables, system properties, network, threads, third-party libraries, the own request | System information (of .NET) |
| CA certificates | Certificates |
| HTTP client, port checker, Base64 | Tools |
| Country, currency, language, time zone data | Countries, currencies, languages and time zones |
| REST API overview | REST API |
| Extended help on the pages, its default in the settings and the choice of each user | Help on the pages, in the same settings |
| Public start page with the source and author, login, imprint, logo | The same, without the login: the administration is opened by its address |

These pages show the inside of the Java framework. There is nothing to show in Xena.Smp:

*   The servlets and their context, the global scope, AJAX functions, API functions, "Go" links, path mappings, the bundles of scripts and styles, the security providers of Java, and the settings of the HTML generator.
*   The stack of each thread: `dotnet-stack` and `dotnet-dump` show it from the outside. System information has the numbers of the threads.
*   Object locks: a record is not locked while somebody edits it. A change of what somebody else has changed meanwhile is refused instead.

## REST API

All calls of phoss-SMP are there with the same paths, bodies and answers; the [README](../README.md#the-writing-rest-api) has the list and the differences. Beyond phoss-SMP every call takes and answers JSON as well as XML, and `/scalar/` and `/openapi/v1.json` describe them.

## Configuration

| phoss-SMP | Xena.Smp |
| --- | --- |
| `smp.backend`, `mongodb.*`, `webapp.datapath`, `webapp.checkfileaccess` | none: everything is in PostgreSQL, only the log is on the disk (`Logging:File`). The export of phoss-SMP and the import here bring data of other backends over. |
| `jdbc.url`, `jdbc.user`, `jdbc.password`, `smp.sql.pooling.*` | `ConnectionStrings:Smp`, with the options of Npgsql for the pool |
| `jdbc.schema` | `search_path` of the database, see "Taking over a phoss-SMP database" in the README |
| `jdbc.debug.*`, `jdbc.execution-time-warning*` | `Logging:LogLevel:Microsoft.EntityFrameworkCore`, also at run time by Log levels; OpenTelemetry |
| `smp.flyway.*`, `smp.status.sql.enabled` | none: the server always brings the tables up to date |
| `smp.identifiertype`, `smp.rest.type`, `smp.timezone`, `smp.forceroot`, `smp.readonly` | `Smp:IdentifierType`, `RestType`, `TimeZone`, `ForceRoot`, `ReadOnly` |
| `smp.publicurl`, `smp.publicurl.mode` | `Smp:PublicUrl`, `PublicUrlMode` |
| `smp.keystore.*`, `smp.truststore.*`, `smpclient.truststore.*` | `Smp:Keystore:*`, `Smp:Truststore:*`. Files are PKCS#12 or PEM; `keytool -importkeystore` converts JKS and BCFKS. |
| `pdclient.*` | `Smp:Directory:*` |
| `http.proxyHost`, `https.proxyHost`, `proxy.username`, … | `Smp:HttpProxy:*` |
| `smp.rest.auth.errordetails`, `payload.on.error`, `log.exceptions`, `delete.notfound.as.ok` | `Smp:Rest:AuthErrorDetails`, `PayloadOnError`, `LogExceptions`, `DeleteNotFoundOk` |
| `smp.rest.remote.queryapi.disabled` | `Smp:Rest:RemoteQueryEnabled` |
| `smp.rest.cache.enabled`, `ttl`, `maxitems` | `Smp:Cache:Duration`, `MemoryDuration`, `MaxMemoryEntries`; the cache is always on, and `ConnectionStrings:Garnet` shares it between the nodes |
| `smp.rest.cache.http.maxage`, `etag`, `lastmodified` | `Smp:Rest:HttpCacheMaxAge`, `HttpCacheETag`, `HttpCacheLastModified` |
| `smp.rest.writableapi.disabled`, `sml.enabled`, `sml.required`, `smp.directory.*` | `Smp:Settings:*` until they are saved on the page Settings |
| `sml.smpid`, `sml.smp.hostname` | `Smp:Sml:SmpId`, `LogicalAddress` |
| `sml.smp.ip` | none: the SML asks for an address that nothing uses; `1.1.1.1` is sent, as phoss-SMP does |
| `sml.connection.timeout`, `sml.request.timeout`, `sml.sync.*`, `sml.repair.chunk.size` | `Smp:Sml:ConnectTimeout`, `RequestTimeout`, `SyncPageDelay`, `SyncRetentionDays`, `RepairChunkSize` |
| `smp.dnscheck.threads` | `Smp:DnsCheck:Parallelism` |
| `smp.dnscheck.async.threshold` | none: the DNS is asked for one page of the list at a time; for all service groups there is the SML comparison |
| `smp.sgimport.threadcount` | none: an import works through the service groups one after the other, in the background |
| `smp.export.retention.days` | `Smp:Jobs:ExportRetentionDays` |
| `smp.status.enabled`, `smp.status.show.certificate.dates`, `smp.ready.timeout` | `Smp:StatusEnabled`, `StatusShowCertificateDates`, `ReadyTimeout` |
| `smp.totp.enabled`, `smp.totp.issuer` | `Smp:Administration:TwoFactorEnabled`, `TwoFactorIssuer` |
| `smp.security.predefined.create` | `Smp:InitialAdministrator:*`: there is no user with a known password |
| `smp.hredelivery.extension`, `smp.hredelivery.accesspointoib` | `Smp:HrEDelivery:Enabled`, `AccessPointOib` |
| `smp.smtp.*`, `smp.errorhandler.*` | `Smp:Mail:*` |
| `csp.*` | `Smp:Administration:ContentSecurity:*` |
| `webapp.security.login.errordetails`, `webapp.servicegroups.extensions.show`, `webapp.systemmsg.usemarkdown` | `Smp:Administration:LoginErrorDetails`, `ShowExtensions`, `SystemMessageMarkdown` |
| `webapp.page.admin.monitoring.sessions.disabled`, `webapp.page.admin.sysinfo.envvars.disabled` | `Smp:Administration:ShowSessions`, `ShowEnvironmentVariables` |
| `webapp.session.cookie.*` | none: the cookie is always `Secure` and `SameSite=Strict` |
| `http.method.options.disabled` | none: nothing needs `OPTIONS` |
| `webapp.nicename.*` | `Smp:IdentifierNames:*` |
| `webapp.directory.name`, `webapp.testversion`, `webapp.logo.*`, `webapp.imprint.*`, `webapp.public.*`, `webapp.secure.*` | `Smp:Appearance:*`; without the style classes of the imprint |
| `webapp.statistics.persist` | none: the statistics count from the start of a node; OpenTelemetry keeps them |
| `global.debug`, `global.production`, `global.debugjaxws` | none: `Logging`, also at run time by Log levels |
