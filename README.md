[![License: Apache 2.0](https://img.shields.io/badge/license-Apache--2.0-blue)](https://www.apache.org/licenses/LICENSE-2.0) [![License: MPL 2.0](https://img.shields.io/badge/core-MPL--2.0-blue)](https://www.mozilla.org/en-US/MPL/2.0/) [![CI](https://github.com/vrbyjimmy/Xena.Smp/actions/workflows/ci.yml/badge.svg)](https://github.com/vrbyjimmy/Xena.Smp/actions/workflows/ci.yml)

# Xena.Smp

**A Service Metadata Publisher (SMP) for Peppol and OASIS BDXR networks on .NET, a port of [phoss-SMP](https://github.com/phax/phoss-smp).**

An SMP tells the senders of an eDelivery network where a participant receives documents: which document types and processes it supports, the URL of its access point and the certificate to encrypt for.

> **The port is complete and ready for its first release.** Everything that phoss-SMP can do is there, and a phoss-SMP database can be taken over. It was tried against the SML of the Peppol test network (T-SML) with an SMP certificate of that network, see [Tried against the Peppol test network](#tried-against-the-peppol-test-network). It has not run in production yet: try it with your own test certificate first.

---

## What it is

*   **PostgreSQL only, through Entity Framework Core.** phoss-SMP can keep its data in XML files, MongoDB or five SQL databases; Xena.Smp has one storage. The database has the structure of phoss-SMP on PostgreSQL, so that an [existing database can be taken over](#taking-over-a-phoss-smp-database).
*   **Access Points as records of their own.** An endpoint can reference an Access Point instead of keeping a URL and a certificate itself. A new certificate or URL is then changed once and holds for every participant. This extension comes from the [fork of phoss-SMP](https://github.com/vrbyjimmy/phoss-smp).
*   **ASP.NET Core Identity** for the users of the administration, with two-factor authentication (TOTP), and tokens for the REST API. They are stored in the tables and formats of phoss-SMP: its users keep their passwords, API tokens, two-factor logins and recovery codes.
*   **Several nodes**: any number of servers on one database, with a distributed cache on [FusionCache](https://github.com/ZiggyCreatures/FusionCache) and [Garnet](https://github.com/microsoft/garnet).
*   **Administration in Vue 3 and TypeScript**, served by the same application as the public API: one process, one image.

## Status

| Part | State |
| --- | --- |
| Domain model: service groups, service information, redirects, business cards, Access Points, transport profiles, SMLs, participant migrations, settings | done |
| PostgreSQL schema (EF Core migrations), managers, audit trail | done |
| Identifiers of Peppol, OASIS BDXR 1 and 2, DBNAlliance and simple | done |
| Public REST API: Peppol SMP 1, OASIS BDXR SMP 1.0 and 2.0, signed responses, HTTP caching | done |
| Multi-node operation with a distributed cache (FusionCache, Garnet), Data Protection keys in PostgreSQL | done |
| Writing REST API, Access Point REST API, bulk changes, import and export, status and readiness | done |
| SML: registration of participants and of the SMP, change of the certificate, comparison and repair, DNS check; Peppol Directory; participant migration between SMPs | done |
| Users, roles, user groups, API tokens and two-factor logins (ASP.NET Core Identity on the tables of phoss-SMP) | done |
| [API of the administration](#the-api-of-the-administration): logins with TOTP, users, user groups, API tokens, settings, audit trail, system message, long-running jobs, service groups, endpoints, redirects, business cards, Access Points, transport profiles, SML, migrations, import and export | done |
| [Web application of the administration](#the-web-application-of-the-administration) (Vue 3, TypeScript): service groups, endpoints, redirects, business cards, Access Points, transport profiles, SML, participant migrations, bulk changes of endpoints and owners, import and export, settings, users, user groups, API tokens, audit trail, jobs, own account | done |
| [Docker image](#docker) for amd64 and arm64, example with two servers | done, published with the first release |
| The same database structure as phoss-SMP with the Access Points of the fork | done |
| The whole REST API in XML and JSON, and its [OpenAPI document and page](#xml-json-and-openapi) | done |
| Everything else that phoss-SMP can do: [the comparison](docs/phoss-parity.md) has each page, call and setting | done |
| [Taking over a phoss-SMP database](#taking-over-a-phoss-smp-database), of phoss-SMP itself and of the fork with Access Points; the answers were compared with those of both | done |
| Cache as in the fork of phoss-SMP: signed responses shared in Garnet, read-only nodes that never write to it | done |
| OpenTelemetry as in the fork of phoss-SMP: traces, metrics and logs by OTLP | done |

### Tried against the Peppol test network

On 1 January 2027, with a G3 test certificate of an SMP, the Docker image on Linux and the server on Windows:

| What | Result |
| --- | --- |
| TLS with the SMP certificate as client certificate, from Linux and from Windows | works |
| Register an SMP, read its registration, unregister it | works |
| Register participants, register one again, remove them | works |
| NAPTR records of the participants in the DNS | there after a few minutes, and after a migration with the URL of the new SMP |
| Compare the service groups with the SML, also for an SMP without participants | works |
| Migrate a participant from one Xena.Smp to another: start, take over, finish | works |
| Cancel a prepared migration | refused: the test SML is older than DomiSML 5.1, and Xena.Smp says so. `start?renew=true` makes a new key instead, with which the migration was finished. |
| Tell the Peppol Test Directory of new and deleted business cards | accepted; whether the Directory then reads the cards was not tried, as these servers were not reachable from outside |
| An existing client of the REST API of phoss-SMP: service groups, endpoints with a shared Access Point, business cards | works unchanged |

The production SML and the production Directory were not tried.

## Projects

*   `src/Xena.Smp.Core`: the domain model, without a database.
*   `src/Xena.Smp.Data`: the EF Core model, its migrations and the managers that read and change the data.
*   `src/Xena.Smp.Server`: the ASP.NET Core server with the public REST API, the administration and the cache: one application, one process. The sources of the web pages (Vue 3, TypeScript, Vite) are in its folder `ClientApp` and are built with it.
*   `tests/Xena.Smp.Tests`: tests on a real PostgreSQL and a Garnet in the test process.

## Using the storage

```csharp
using Microsoft.Extensions.DependencyInjection;
using Xena.Smp.Data;
using Xena.Smp.Data.Managers;
using Xena.Smp.Domain;
using Xena.Smp.Identifiers;

await using var services = new ServiceCollection()
    .AddSmpData("Host=localhost;Database=smp;Username=smp;Password=smp")
    .BuildServiceProvider();

// creates or updates the tables
await services.GetRequiredService<SmpDatabaseInitializer>().InitializeAsync();

var participant = new ParticipantIdentifier("iso6523-actorid-upis", "9915:test");
await services.GetRequiredService<ServiceGroupManager>().CreateAsync("admin", participant);

var accessPoint = await services.GetRequiredService<AccessPointManager>()
    .CreateAsync("main", "https://ap.example.org/as4", "MIIC...");

var endpoint = new SmpEndpoint(SmpEndpoint.CreateUniqueId(), "peppol-transport-as4-v2_0", accessPoint);
var process = new SmpProcess(new ProcessIdentifier("cenbii-procid-ubl", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"), [endpoint]);
var documentType = new DocumentTypeIdentifier(
    "busdox-docid-qns",
    "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2::Invoice##urn:cen.eu:en16931:2017#compliant#urn:fdc:peppol.eu:2017:poacc:billing:3.0::2.1");
await services.GetRequiredService<ServiceInformationManager>()
    .MergeAsync(new SmpServiceInformation(participant, documentType, [process]));
```

## Running the server

`src/Xena.Smp.Server` migrates the database at start-up (and creates the first administrator, see below) and answers the public queries of the configured specification:

| Query | Peppol SMP 1 and OASIS BDXR SMP 1 | OASIS BDXR SMP 2 |
| --- | --- | --- |
| Service group | `GET /{participant}` | `GET /bdxr-smp-2/{participant}` |
| Service metadata (signed) | `GET /{participant}/services/{document type}` | `GET /bdxr-smp-2/{participant}/services/{document type}` |
| Complete service group | `GET /complete/{participant}` | - |
| Business card | `GET /businesscard/{participant}` | `GET /businesscard/{participant}` |

`HEAD` of the first two is answered when HTTP caching is on. The settings are in `appsettings.json` or in environment variables (`Smp__RestType=bdxr2`):

| Setting | Default | Meaning |
| --- | --- | --- |
| `ConnectionStrings:Smp` | | The PostgreSQL database, through PgBouncer, e.g. `Host=pgbouncer;Port=6432;Database=smp;...`; see [PgBouncer](#pgbouncer). |
| `ConnectionStrings:Garnet` or `Smp:Cache:Garnet` | empty | Garnet (or Redis), e.g. `garnet:6379`. Empty: each node caches in its memory alone. |
| `Smp:IdentifierType` | `peppol` | `peppol`, `peppol-lax`, `simple`, `bdxr1`, `bdxr2` or `dbnalliance`. |
| `Smp:RestType` | `peppol` | `peppol`, `bdxr` (OASIS BDXR SMP 1) or `bdxr2`. |
| `Smp:PublicUrl`, `Smp:PublicUrlMode` | empty, `default` | The URL in the responses, always `https`: the configured one with the path of the application (`https://smp.example.org/smp`), or built by `request`, `x-forwarded-header`, `forwarded-header`. |
| `Smp:TrustedProxies` | empty | Addresses or networks (`["10.0.0.0/8"]`) of the reverse proxies where HTTPS ends, see [HTTPS](#https). Only the proxies: a client in such a network could pretend to have any address. |
| `Smp:ForceRoot` | `false` | Leave the path of the application out of the URLs built from the request (behind a proxy that strips it). |
| `Smp:Keystore:Path`, `Password`, `KeyAlias` | | The PKCS#12 file with the signing key; the alias is the name of the entry (or the common name of its certificate). A PEM certificate with `PrivateKeyPath` works too. |
| `Smp:Truststore:Path`, `Password` | `truststores/peppol.pem` with the `RestType` `peppol`, else empty | A PKCS#12 or PEM file with the authorities trusted for the SML, the Peppol Directory and the answers of other SMPs; a chain must end in a root certificate of it. The server comes with those of phoss-SMP: `truststores/peppol.pem` for the production network and `truststores/peppol-test.pem` for the test network, which must be set there. They do not have the authority of the SMLs of the European Commission (`*.ec.europa.eu`): these need an own file, or an empty path for the authorities of the system. |
| `Smp:HttpProxy:Address`, `UserName`, `Password`, `Bypass` | empty | The proxy for all calls to the outside, e.g. `http://proxy.example.org:8080`, and the hosts called without it (`["*.example.org"]`). Empty: that of the system (`HTTPS_PROXY`, `NO_PROXY`). |
| `Smp:Rest:HttpCacheMaxAge`, `HttpCacheETag`, `HttpCacheLastModified` | off | HTTP caching of the responses. |
| `Smp:Rest:PayloadOnError` | `true` | Tell the reason of an error in the body. |
| `Smp:Cache:Duration`, `MemoryDuration` | 30 min, 1 min | How long a value stays in Garnet and in the memory of a node. |
| `Smp:Cache:MissDuration`, `MaxMemoryEntries` | 10 s, 100 000 | How long a node remembers an unknown participant (in memory only), and how many values a node keeps. |
| `Smp:Rest:AuthErrorDetails` | `false` | Tell why a login of the REST API failed; else only "Username and/or password are invalid!". |
| `Smp:Rest:BasicAuthEnabled` | `true` | Accept `Authorization: Basic` (user name and password) beside API tokens. |
| `Smp:Rest:DeleteNotFoundOk` | `false` | Answer a DELETE of something that does not exist with 204 instead of 404. |
| `Smp:Rest:LogExceptions` | `false` | Write the whole exception of a request that failed to the log, with its stack trace. |
| `Smp:Rest:RemoteQueryEnabled`, `RemoteQueryTimeout`, `RemoteQueryParallelism`, `RemoteQueryPrivateNetworks` | `false`, 30 s, 16, `false` | Let everybody [look up participants of other SMPs](#participants-of-other-smps), how long a call of the other SMP may take, how many lookups a node does at a time (the others wait, after 10 seconds they are answered 503), and whether it may be in a private network. |
| `Smp:Rest:MaxRequestBodySize`, `MaxImportBodySize` | 10 MB, 512 MB | The largest request body of the API and of an import. |
| `Smp:ReadOnly` | `false` | A node that only answers the public queries: no writing API, no import or export, no administration. It writes neither to the database nor to Garnet; see [Several nodes](#several-nodes). |
| `Smp:TimeZone` | `UTC` | The time zone of the times in the database, and of dates and times without a zone in requests (`smp.timezone` of phoss-SMP), e.g. `Europe/Vienna`. Set it only for a database of phoss-SMP that had it, and never change it later. |
| `Smp:StatusEnabled` | `false` | Answer `/smp-status/` with the versions and the configuration. |
| `Smp:StatusShowCertificateDates` | `true` | Tell there the validity of the signing certificate too. |
| `Smp:ReadyTimeout` | 2 s | The time limit of the database check of `/smp-ready`. |
| `Smp:InitialAdministrator:UserName`, `Password` | empty | In an empty database, the first user, in the user group "Administrators". Remove the password once the server has started. |
| `Smp:Administration:SessionTimeout` | 1 h | A login of the administration ends when the web application was not used for this long. |
| `Smp:Administration:LongestSession` | 12 h | A login ends after this time even when it is used all the time. |
| `Smp:Administration:LoginAttemptsPerMinute` | 20 | How many passwords and two-factor codes a client address may try on a node per minute; `0` = no limit. Wrong passwords of the REST API have the same limit, counted apart. |
| `Smp:Administration:LoginErrorDetails` | `false` | Tell why a login of the administration failed; else nobody learns which users exist. |
| `Smp:Administration:TwoFactorIssuer` | `Xena.Smp` | The name of this SMP in authenticator apps. |
| `Smp:Administration:TwoFactorEnabled` | `true` | Whether users can set up the two-factor login. `false`: no login asks for a code, not even of users who have set it up. |
| `Smp:Administration:ShowExtensions` | `false` | Show the extensions in the list of the service groups. |
| `Smp:Administration:ShowSessions`, `ShowEnvironmentVariables` | `true` | The page of the logins of all users, and the environment variables in the system information (those that look like a secret without their value). |
| `Smp:Administration:NetworkTools` | `true` | Administrators can let the server call an address and try ports, to see what it reaches. That includes the private network; only names of link-local addresses, where many clouds tell the secrets of a machine, are refused. Switch it off where administrators must not see that network. |
| `Smp:Administration:SystemMessageMarkdown` | `true` | Paragraphs, lists, links and emphasis of Markdown in the system message. |
| `Smp:Administration:ContentSecurity:Enabled`, `ReportOnly`, `ReportingEnabled` | `true`, `false`, `false` | The Content Security Policy of the pages: whether there is one, whether browsers only report what it forbids, and whether they report to `/smp-cspreporting`, which writes to the log. |
| `Smp:Mail:Host`, `Port`, `UserName`, `Password`, `Ssl`, `StartTls`, `Timeout` | empty, `StartTls` `true`, 10 s | The mail server by which errors are sent (without a port: 587, with `Ssl` 465, without either TLS 25), see [Watching the servers](#watching-the-servers). Nothing is sent without a host, a sender and a receiver. |
| `Smp:Mail:From`, `FromName`, `To` | empty | The sender and the receivers of these e-mails. |
| `Smp:Appearance:ApplicationName`, `DirectoryName`, `TestVersion` | `Xena.Smp`, `Peppol Directory`, `false` | The names on all pages, the login too, and whether they say that this is a test system. |
| `Smp:Appearance:LogoPath` or `LogoUrl` | empty | The logo of the public start page, the login and the administration: an image file of the server, or an `https` URL. It is shown on white. |
| `Smp:Appearance:ImprintText`, `ImprintUrl`, `ImprintInNewTab` | empty | The imprint at the end of all pages, where it leads to (`https`, `http` or `mailto:`), and whether in a new tab. |
| `Smp:Appearance:ShowApplicationName`, `ShowSource`, `ShowAuthor` | `true` | What the public start page tells about the software; the name comes with the version and the number of the build. |
| `Smp:IdentifierNames:DocumentTypesPath`, `ProcessesPath` | empty | Own lists of the readable names of document types and processes, in the XML format of phoss-SMP. Empty: the built-in lists. |
| `Smp:HrEDelivery:Enabled`, `AccessPointOib` | `false` | The extension of the Croatian eDelivery in the responses of OASIS BDXR SMP 1: the OIB number of the participant (its custom property `hr.oib`, or its identifier `9934:...`) and that of the Access Point. |
| `Smp:Sml:SmpId`, `LogicalAddress` | empty | The ID of this SMP in the SML, and the URL it is registered with (empty: `Smp:PublicUrl`). See [SML and Peppol Directory](#sml-and-peppol-directory). |
| `Smp:Sml:RequestTimeout` | 30 s | The time limit of a call to the SML; `00:00:00` = none. |
| `Smp:Sml:ConnectTimeout`, `Smp:Directory:ConnectTimeout` | 15 s | How long the connection to them may take. |
| `Smp:Sml:Parallelism` | 4 | How many participants a node registers, removes or migrates at a time; the others wait, after a minute they are answered 503. Each keeps a database connection during the call, a migration up to two: over all nodes stay well below `default_pool_size` of PgBouncer. |
| `Smp:Sml:SyncPageDelay`, `SyncRetentionDays`, `RepairChunkSize` | 0, 30, 100 | The comparison with the SML: the pause between two pages, how long its reports are kept (0 = for ever), and how many participants a repair sends in one call. |
| `Smp:Directory:RequestTimeout`, `Parallelism` | 30 s, 4 | The time limit of a call to the Peppol Directory, and how many a node sends at a time. |
| `Smp:Directory:Keystore:*`, `Smp:Directory:Truststore:*` | empty | Another key and other trusted authorities for the Peppol Directory, as `Smp:Keystore` and `Smp:Truststore`, which are used when these are empty. |
| `Smp:Jobs:ExportRetentionDays`, `ImportRetentionDays` | 30, 365 | After how many days the file of an export or the report of an import is deleted from the list of jobs, when the next one starts; 0 = never. |
| `Smp:DnsCheck:Servers`, `Parallelism` | empty, 8 | The DNS servers (IP addresses; empty: those of the system) of the DNS check and of the lookup of participants of other SMPs, and how many lookups of the check run at a time. They must answer NAPTR records: the DNS of Docker Desktop leaves them out, and every participant looks not registered. |
| `Smp:Settings:*` | | The values of the runtime settings until they are saved for the first time: `SmlEnabled` (`false`), `SmlInfoId`, `SmlRequired`, `DirectoryIntegrationEnabled` (`true`), `DirectoryIntegrationAutoUpdate` (`true`), `DirectoryHostName` (`https://directory.peppol.eu`), `RestWritableApiDisabled` (`false`). |
| `Logging:LogLevel:*` | `Information`, `Microsoft.AspNetCore` `Warning` | What is logged, by the start of the name of the logger. |
| `Logging:File:Path` | `logs` | The folder of the log in files, in that of the application unless it is absolute; empty = no files. See [Watching the servers](#watching-the-servers). |
| `Logging:File:RetainedDays` | 14 | How many days of the log are kept, today included. |
| `Logging:File:MaxFileMegabytes` | 10 | The size after which the next file of the day begins. |
| `Logging:File:LogLevel:*` | as `Logging:LogLevel` | Other levels for the files only. |
| `Smp:OpenTelemetry:Enabled` | `false` | Send traces, metrics and logs to an OpenTelemetry collector, see [OpenTelemetry](#opentelemetry). |
| `Smp:OpenTelemetry:ServiceName` | `xena-smp` | The service name, the same on all nodes. |
| `Smp:OpenTelemetry:Endpoint` | `http://localhost:4317` | The address of the collector (OTLP over gRPC). |
| `Smp:OpenTelemetry:MetricsInterval` | 30 s | How often the metrics are sent. |

The files of the certificates and of the names can be replaced while the server runs: each node looks once a minute whether they have changed, and an administrator can load them at once (on the node that answers). When a file can not be read then, the former certificates or names stay in use, and the page "Tasks and problems" tells it. At the start there are no former ones: then nothing is sent to the SML or the Peppol Directory over HTTPS without the configured truststore, and the built-in names are used.

### Docker

The [`Dockerfile`](Dockerfile) makes one image with the server and the web application of the administration, for amd64 and arm64. It does not run as root, and writes nothing but its log, into `/app/logs`. A release publishes it as `ghcr.io/vrbyjimmy/xena.smp`; until the first one, build it in the folder of the repository:

```bash
docker build -t xena-smp .
```

[`docker/compose.yml`](docker/compose.yml) is an example of a whole installation: two servers behind [Caddy](https://caddyserver.com/), where HTTPS ends, with Garnet, PgBouncer and PostgreSQL.

```bash
cd docker
cp .env.example .env     # then set the passwords in it
docker compose up -d
```

The administration is at `https://localhost/admin/`. Caddy makes a certificate of its own, which a browser warns of; `docker/Caddyfile` says how to get a real one. To answer signed queries the servers need the certificate of the SMP: put the PKCS#12 file into `docker/keystore`, readable for the user of the container (ID 1654), set its password in `.env`, and take the comments off the lines of the keystore in `compose.yml`. The example keeps the log files of each server in a volume of its own. It leaves the Peppol Directory off and names the test Directory; both are changed in the settings.

Without a proxy the server does HTTPS itself: mount the certificate and set `Kestrel__Endpoints__Https__Url=https://*:8443`, `Kestrel__Endpoints__Https__Certificate__Path` and `Kestrel__Endpoints__Https__Certificate__Password`. For the probes of an orchestrator there are `/ping` (the process) and `/smp-ready` (with the database), by HTTP too; a server that does HTTPS itself listens to HTTP only with `Kestrel__Endpoints__Http__Url=http://*:8080`.

### HTTPS

HTTPS is required, as the Peppol SMP specification requires since 1.4.0. A request by HTTP is refused with 403 and not redirected (the specification advises against redirects); only the probes `/ping` and `/smp-ready` answer by HTTP too. There are two ways:

*   The server has the certificate itself: `Kestrel:Endpoints:Https:Url` = `https://*:443`, `Kestrel:Endpoints:Https:Certificate:Path` and `Password` (or `KeyPath` for PEM files). TLS 1.2 and 1.3 are offered.
*   HTTPS ends at a reverse proxy that sends `X-Forwarded-Proto: https` (or `Forwarded: proto=https`). The proxy must be on the same machine or in `Smp:TrustedProxies`; the header of anyone else is ignored. What it says counts even when the proxy itself connects by HTTPS: in a chain of proxies the last one must pass on how the client connected, not how the proxy before it did.

### SML and Peppol Directory

Both are called with the certificate of the keystore as the TLS client certificate, so it must be the SMP certificate of the network.

*   **SML.** With `SmlEnabled`, a new service group is registered in the selected SML before it is stored, and removed from it before it is deleted; when the database fails, the call is taken back, and so is a registration whose answer gets lost. When it is not certain what the SML did, the message says so and how to go on (`create-in-sml=false`, `delete-in-sml=false`), and the comparison with the SML finds the difference. `SmlInfoId` is the ID of a predefined SML (`peppolprod`, `peppoltest`…) or of one of your own. The SMP itself must be registered there under `Smp:Sml:SmpId` first.
*   **Peppol Directory.** It is **on by default and points to the production Directory**, as in phoss-SMP. For a test system set `DirectoryHostName` to `https://test-directory.peppol.eu`, or switch it off. The Directory is told in the background when a business card or the service information of a participant with one changes; a failure is logged and does not fail the change. `POST /businesscard/{participant}/push` tells it again.
*   **Migration** of a participant to another SMP: `PUT /migration/outbound/start/{participant}` gives the migration key to pass on; once the other SMP has taken the participant, `PUT /migration/outbound/finalize/{participant}` deletes the service group here (the SML is not told: it has the new SMP already). `cancel` ends it. The other direction is `PUT /migration/inbound/{participant}/{key}`, or `PUT /migration/inbound` with `<migration><participantID>…</participantID><migrationKey>…</migrationKey></migration>`, which registers the participant with this SMP and creates an empty service group.

### PgBouncer

The server connects to PostgreSQL through [PgBouncer](https://www.pgbouncer.org/) in the transaction mode (`pool_mode = transaction`). It uses nothing that lives longer than a transaction: the locks between the nodes are transaction locks. Create the database before the first start; the tables are made by the server. An import, an export, a bulk change, a migration call and a comparison with the SML or its repair hold one connection of the pool for their lock beside the one they work with, and the creation and deletion of a service group keep their transaction open while the SML is called (up to twice `Smp:Sml:RequestTimeout`). So leave `idle_transaction_timeout` of PgBouncer and `idle_in_transaction_session_timeout` of PostgreSQL off, or longer than the longest of these takes.

### Taking over a phoss-SMP database

Xena.Smp starts on the PostgreSQL database of a phoss-SMP 8, or of the [fork with Access Points](https://github.com/vrbyjimmy/phoss-smp), and keeps everything in it: service groups, endpoints, business cards, settings, the audit trail, and the users with their passwords, API tokens and two-factor logins. Data in XML files, MongoDB or another SQL database goes over by the export of phoss-SMP and the import here; users do not.

1.  Update phoss-SMP to 8.5 or later and start it once (the database must have at least its version V38), then **stop it on all nodes and make a backup of the database**. There is no way back but the backup: phoss-SMP must not run on the database afterwards.
2.  phoss-SMP keeps its tables in the schema `smp` unless `jdbc.schema` says otherwise. Make it the default of the database, as a connection through PgBouncer can not choose one: `ALTER DATABASE smp SET search_path = smp;`, then `RECONNECT` in the console of PgBouncer, or restart it. The user of the SMP must own the tables (`ALTER TABLE … OWNER TO`, or `REASSIGN OWNED` unless they belong to `postgres`) and may create tables in the schema and temporary tables in the database (`GRANT CREATE ON SCHEMA`, `GRANT TEMPORARY ON DATABASE`, where these were taken away).
3.  Carry the configuration over: `ConnectionStrings:Smp`, `Smp:Keystore` (the same key), `Smp:TimeZone` (`smp.timezone`), `Smp:IdentifierType`, `Smp:RestType`, `Smp:PublicUrl`, `Smp:Sml:SmpId`.
4.  Start one node. It adds what the database lacks (the changes of later versions up to V42 and the Access Points), compares all tables with its own, and logs `Took over the database of phoss-SMP`. If anything else differs, it stops with a list of the differences and has changed nothing. Additional indexes and tables do no harm.

Transport profiles and SMLs are left as they are; a database that has none gets none. The user group "Administrators" gets the role "Administrator", which phoss-SMP does not have.

### OpenTelemetry

With `Smp:OpenTelemetry:Enabled` a node sends traces, metrics and logs by OTLP over gRPC to a collector, by default on the same machine. A setting that is empty comes from the standard `OTEL_*` variable (`OTEL_SERVICE_NAME`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_METRIC_EXPORT_INTERVAL`), else it has its default. Without a collector the server works as usual; only an `Endpoint` or `MetricsInterval` that is no valid value stops it at the start, as any wrong setting does.

- **Metrics**: `http.server.request.duration`, `http.server.request.count` and `http.server.active_requests` with the names, attributes and buckets of the fork of phoss-SMP; `smp.cache.invalidations`, `smp.cache.garnet.connected`, and those of FusionCache (hits and misses) and of the .NET runtime. `http.route` is a template such as `/{ServiceGroupId}/services/{DocumentTypeId}`, `not-found` for every 404 and `other` for an unknown path or a request refused because it came by HTTP.
- **Traces**: each request except `/ping` and `/smp-ready`, continuing the trace of the caller (`traceparent`), with the calls to PostgreSQL and the cache, the SML and the Peppol Directory, signing, export, import and bulk changes. The spans have the path, so the identifier of the participant too, and the SQL without the values of its parameters.
- **Logs** as the `Logging` section selects them, linked to their trace.
- `service.instance.id` is `host:process id`, which tells the nodes apart.

A collector that prints what it gets:

```yaml
receivers:
  otlp:
    protocols:
      grpc:
        endpoint: localhost:4317
exporters:
  debug:
service:
  pipelines:
    traces: { receivers: [otlp], exporters: [debug] }
    metrics: { receivers: [otlp], exporters: [debug] }
    logs: { receivers: [otlp], exporters: [debug] }
```

### XML, JSON and OpenAPI

Every call of the REST API takes and answers both XML and JSON. Three public addresses describe it, without a login:

*   `/scalar/`: a page ([Scalar](https://github.com/scalar/scalar)) with every call, its parameters and examples, which can also be tried there. It loads nothing from other servers. A call is tried at the address of the page, so with a fixed `Smp:PublicUrl` open the page there.
*   `/openapi/v1.json`: the OpenAPI 3.1 document, for generators of clients. It follows the configuration: the documents of `Smp:RestType`, and only the calls that the server answers (a read-only node has no writing ones).
*   `/public/`: the start page, which links both.

`Content-Type` says what the body is (JSON or XML; without it, or with another type, XML, and JSON for the bulk changes), `Accept` what the answer should be. Without a preference in `Accept` the answer is as in phoss-SMP: XML, and JSON for the bulk changes, the status and the questions to other SMPs. Errors are a text as in phoss-SMP, or `{ "status": 404, "message": "…" }` when JSON is asked for.

```bash
curl -H 'Accept: application/json' https://smp.example.org/iso6523-actorid-upis%3A%3A9915%3Atest
curl -X PUT -H 'Authorization: Bearer …' -H 'Content-Type: application/json' \
  -d '{ "ParticipantIdentifier": { "scheme": "iso6523-actorid-upis", "value": "9915:test" }, "ServiceMetadataReferenceCollection": {} }' \
  https://smp.example.org/iso6523-actorid-upis%3A%3A9915%3Atest
```

The JSON has the names of the XML: an element is an object with its attributes and elements. What may repeat is always an array, the text of an element that can have attributes is its `value`, and an extension is a text with its XML (`any`). An unknown name is refused. **Service metadata in JSON has no signature**, because the signature of the specifications is one of the XML: an Access Point that sends documents asks for the XML, which is what it gets without an `Accept` header.

The paths of the export and import say the format themselves (`/xml/v1`, `/json/v1`).

### Compression

Responses are compressed when the client accepts it: by `zstd` when it is in `Accept-Encoding`, else by `gzip`.

### The writing REST API

The REST API of phoss-SMP: the same paths, bodies and answers, and [all of it in JSON too](#xml-json-and-openapi). A call that changes something needs `Authorization: Bearer <API token>` or `Authorization: Basic <user name:password>`; a service group can be changed only by its owner. These calls and the reading ones, but not `/ping`, `/smp-ready` and `/smp-status/`, are answered below `/api` too (`/api/{participant}`), for clients that had phoss-SMP at such an address; when `Smp:PublicUrl` is set, the URLs in the answers start with it, without `/api` unless it has it.

| Call | Who |
| --- | --- |
| `PUT`, `DELETE /{participant}` (`?create-in-sml=false`, `?delete-in-sml=false`) | any user; the owner |
| `PUT`, `DELETE /{participant}/services/{document type}` (endpoints or a redirect), `DELETE /{participant}/services` | the owner |
| `PUT /{participant}/services/{document type}/{process}` (one endpoint), `DELETE` (the process) | the owner |
| `GET`, `PUT`, `DELETE /{participant}/customproperties[/{name}]`, `PUT /{participant}/customproperties/{public or private}/{name}` | anyone reads the public ones; the owner |
| `PUT`, `DELETE /businesscard/{participant}` | the owner, when the Peppol Directory integration is on |
| `POST /businesscard/{participant}/push` (tell the Peppol Directory again) | the owner |
| `GET /migration/outbound`, `/migration/inbound` (`?state=inprogress`, `migrated` or `cancelled`) | the owner sees those of own participants; administrators all |
| `PUT /migration/outbound/{start, cancel, finalize}/{participant}` (`start?renew=true` makes a new key) | the owner; administrators |
| `PUT /migration/inbound/{participant}/{key}`, `PUT /migration/inbound` (the key in the body) | any user, who becomes the owner; for a participant that is here already its owner; administrators |
| `GET /list/{user}` | the user |
| `GET /servicegroupids/all` | any user |
| `GET /accesspoint/list`, `GET`, `PUT`, `DELETE /accesspoint/name/{name}`, `POST /accesspoint/name/{name}/use-for-matching-endpoints` | administrators |
| `POST /endpoints/{url, technicalcontacturl, servicevalidity, certificate}/bulk-change` (`?wait=true` waits for the result) | administrators |
| `GET /exchange/export/all/{xml or json}/v1`, `/exchange/export/outboundmigip/{xml or json}/v1` | administrators |
| `GET /exchange/export/byowner/{user}/{xml or json}/v1`, `/exchange/export/specific/{participant}/{xml or json}/v1` | the user or the owner; administrators |
| `PUT /exchange/import/{xml or json}/v1/{default owner}` (`?overwrite-existing=true`, `?dry-run=true`) | administrators |
| `GET /ping`, `/smp-ready`, `/smp-status/` | anyone |
| `GET /smpquery/{participant}`, `/smpquery/{participant}/{document type}`, `/businesscardquery/{participant}` | anyone, when `Smp:Rest:RemoteQueryEnabled` is on |

As in phoss-SMP, the `PUT` of one endpoint adds an endpoint: one whose validity overlaps another of the same transport profile is refused (change it by the `PUT` of the whole service metadata). A bulk change of the validity sets the dates as given and does not look for overlaps, as in phoss-SMP. An endpoint whose address is `accesspoint:{name}` and that has no certificate takes both from that Access Point. The export and import files are those of phoss-SMP (XML version 1.0), so that data moves between the two. Where Xena.Smp differs from phoss-SMP:

*   The user is checked before the body is read, Basic authentication is refused for users with two-factor authentication and can be switched off, and the password of a user locked out of the administration is refused; API tokens go on working. Failed passwords of the API do not lock a user out (anyone could lock any user out by them), but after too many a client address is answered 429 (`Smp:Administration:LoginAttemptsPerMinute`).
*   The Access Point API, the bulk changes, the export of all and the import are for administrators only.
*   An import checks the lengths of all values and the business cards first, and replaces each service group with everything below it in one transaction. Participant migrations, and a business card that is not in the file, stay (phoss-SMP deletes them).
*   An endpoint without its own valid URL and certificate (or an Access Point) is refused, and so is what can not be stored: several certificates of an endpoint or several redirects of a document type in OASIS BDXR SMP 2.
*   The URL and the certificate of an Access Point are checked when it is saved.
*   A `PUT` of an existing service group keeps its custom properties.
*   Endpoints and a redirect of one document type replace each other (phoss-SMP keeps both and keeps answering the redirect).
*   An export, an import and a bulk change run once at a time in the whole cluster (a PostgreSQL advisory lock), not only on one node; a second bulk change is answered 503 while one runs.
*   A write that conflicts with a concurrent one is answered 409.
*   A migration is seen, started, cancelled and finished only by the owner of the participant and by administrators; one call at a time for a participant in the whole cluster, another one is answered 503. In the same way a service group is not created or deleted twice at once in the SML; the second call is answered 409. The migration key is left out of the traces and of the logs (except those of ASP.NET Core itself, which write the path of each request once `Logging:LogLevel:Microsoft.AspNetCore` is `Information` or lower; the call without it in the path has the key in the body).
*   A finished outbound migration only deletes the entry in the Peppol Directory and does not take it over first (phoss-SMP does both), so that this SMP does not become the owner of an entry that the new SMP may have made already.
*   The text of an error is without the kind (`Not found: `) and the URL of the request. With OASIS BDXR SMP 2, which has no complete service group and no list of service groups, these calls are answered 404 and 400 and not 500.
*   The TLS certificate and the host name of the SML and of the Peppol Directory are always checked.
*   A repair of differences to the SML leaves out those that are gone by the time they are sent, and refuses a comparison with another SML or another SMP ID. The DNS check tells a participant that is not registered from a lookup that failed.

### Participants of other SMPs

With `Smp:Rest:RemoteQueryEnabled`, `/smpquery/` and `/businesscardquery/` answer (in JSON, or in XML when `Accept` asks for it) what the SMP of any participant says about it. The server finds that SMP by the DNS of the configured SML, asks it, follows one redirect and checks the signature. Whose certificate signed it is checked with `Smp:Truststore`; when that is empty, the answer tells the certificate (`signatureCertificateDetails`). It calls only `http` and `https` URLs at public addresses, so that nobody reaches the servers beside it by this way. With an HTTP proxy it checks the addresses that it can find itself; the proxy should refuse those of the private network too. As in phoss-SMP it is off (and answered 412), because everybody can make the server send requests by it.

### The web application of the administration

The server serves it at `/admin/`. `/` leads to the public start page `/public/`, which does not tell where the administration is: who needs it knows the address. Log in as the first administrator (`Smp:InitialAdministrator`) or as another user with the role "Config". As in phoss-SMP, such a user may change all service groups, not only the own ones. A node with `Smp:ReadOnly` has neither the web application nor its API.

It is a part of the server, not an application of its own: `dotnet build`, `dotnet run` and `dotnet publish` of `src/Xena.Smp.Server` build it too, when its sources in `ClientApp` have changed. That needs Node.js 22.12 or later; `-p:SkipWebApplication=true` builds the server without it. To see changes of the pages at once while working on them, run `npm run dev` in `ClientApp` beside the server; `XENA_SMP_SERVER` is the address of the server (`https://localhost:5001`).

*   All of it comes from the server itself, and the content security policy allows nothing else. The QR code of the two-factor login is drawn in the browser.
*   When a login ends, the page stays below the login form, with everything that was entered.
*   A record that someone else has changed meanwhile (all but transport profiles and the system message, where the last change counts) is not overwritten: the page says so and can load it again.
*   The days of the validity of an endpoint are those of `Smp:TimeZone`, and it ends at the start of its last day, as in phoss-SMP. A time set by the REST API stays as long as its day is not changed.

### Watching the servers

*   **Log files.** Each node writes its log into the folder `logs` too: `smp-20270101.log`, then `smp-20270101-1.log` and so on when a file has reached `Logging:File:MaxFileMegabytes`, and a new file every day (days and times of the time zone of the machine). Files older than `Logging:File:RetainedDays` are deleted. The user of the server must be allowed to write there; if not, it says so on its error output and goes on without files. Two nodes on one machine need a folder each.
*   **Log levels** can change while the servers run, on the page of that name. All nodes follow within a minute, and it stays so after a restart until it is removed there.
*   **Errors by e-mail.** With `Smp:Mail` a node sends what it logs as an error to the addresses in `To` (several with commas). It sends once a minute, and what fails at the same place again within an hour comes with its number and texts after that hour. The page "E-mails" has a test and those that could not be sent.
*   **Statistics** are those of the node that answers, since its start: requests, calls of other servers, and the repeated tasks. For all nodes and over time there is [OpenTelemetry](#opentelemetry).

### The API of the administration

The web application uses a JSON API below `/api`, in the same process as the public API. For programs there is the REST API above with its API tokens; this one is for a browser and may change with the web application.

| Call | Who |
| --- | --- |
| `POST /api/session` (`userName`, `password`), `POST /api/session/two-factor` (`code`), `GET`, `DELETE /api/session` | anyone; the user |
| `GET /api/application` (its name, logo and imprint) | anyone |
| `GET`, `PUT /api/system-message` | anyone reads it; administrators |
| `PUT /api/account/password`, `/api/account/two-factor` (set up, confirm, recovery codes, disable), `/api/account/help` (open or closed) | the user, for the own account |
| `GET`, `PUT /api/settings` | users with the role "Config" |
| `GET`, `POST /api/service-groups`, `/api/endpoints`, `/api/redirects`, `/api/business-cards` (lists: `search`, `skip`, `take`) | users with the role "Config" |
| `GET`, `PUT`, `DELETE /api/service-group?id=`, `/api/endpoint?serviceGroupId=&documentTypeId=&processId=&endpointId=`, `/api/redirect?serviceGroupId=&documentTypeId=`, `/api/business-card?serviceGroupId=`; `DELETE /api/endpoints?serviceGroupId=&documentTypeId=&processId=` (all of a process or document type) | users with the role "Config" |
| `POST /api/business-card/push?serviceGroupId=`, `POST /api/business-cards/push` (all, in the background; the result is a job) | users with the role "Config" |
| `GET`, `POST /api/transport-profiles`, `POST /api/transport-profiles/defaults` (adds those of Peppol that are missing), `PUT`, `DELETE /api/transport-profile?id=`, `GET /api/form-options`, `/api/owners`, `/api/overview` | users with the role "Config" |
| `GET /api/access-points`, `GET /api/access-points/{id}`; `POST`, `PUT`, `DELETE` | users with the role "Config"; administrators |
| `/api/users`, `/api/user-groups`, `/api/roles`, `/api/api-tokens` | administrators |
| `GET /api/access-points/{id}/endpoint-count`; `POST /api/access-points/{id}/use-for-matching-endpoints` | users with the role "Config"; administrators |
| `GET /api/smls`, `/api/smls/{id}`; `POST`, `PUT`, `DELETE` | users with the role "Config"; administrators |
| `GET`, `POST`, `PUT`, `DELETE /api/sml/registration`, `GET /api/sml/participant-count`, `POST /api/sml/certificate` | administrators |
| `GET`, `POST /api/sml/comparisons`, `GET /api/sml/comparisons/{id}`, `.../participants`, `.../report`, `POST .../repair` (in the background; the result is a job) | administrators |
| `GET /api/migrations`, `POST /api/migrations/outbound`, `/inbound`, `/{id}/renew`, `/{id}/cancel`, `/{id}/finalize`, `DELETE /api/migrations/{id}` (the record alone) | users with the role "Config", for their own participants; administrators |
| `POST /api/dns-check` (at most 100 service groups) | users with the role "Config" |
| `GET /api/export/own`, `/api/export/service-group?id=` (at once) | users with the role "Config"; a service group by its owner and by administrators |
| `GET`, `POST /api/exports` (all, those of an owner or those of the outbound migrations), `GET /api/exports/{id}/file`; `POST /api/import`, `GET /api/import/{id}` (in the background; the result is a job) | administrators |
| `GET`, `POST /api/bulk-changes/{url, technicalcontacturl, servicevalidity, certificate, owner}`, `GET /api/bulk-changes/{kind}/value?key=` (in the background; the result is a job) | administrators |
| `GET /api/audit`, `GET /api/jobs`, `/api/jobs/running`, `GET`, `DELETE /api/jobs/{id}` | administrators |
| `GET /api/problems`, `/api/configuration` (without the secrets), `/api/certificates`; `POST /api/certificates/reload` | administrators |
| `POST`, `DELETE /api/service-group/sml?id=` (registers the participant in the SML or removes it; the service group stays) | users with the role "Config" |
| `GET /api/logins`, `DELETE /api/logins/{id}`; `GET`, `PUT /api/log-levels`; `GET /api/statistics`, `/api/database`, `/api/system-information` | administrators |
| `GET /api/mails` (those that could not be sent), `POST /api/mails/test`, `/api/mails/{id}/send`, `DELETE /api/mails/{id}`; `POST /api/tools/http`, `/api/tools/ports` | administrators |
| `GET /api/identifier-names/{document-types, processes}`; `POST /api/identifier-names/reload` | users with the role "Config"; administrators |

*   **Logins.** Users with the role "Config" may log in; the user groups "Administrators" and "Config user" give it. With two-factor authentication the password is followed by the code of the authenticator app or by a recovery code. The login is a cookie (`HttpOnly`, `Secure`, `SameSite=Strict`) that is valid on every node. Each call reads the user again, so a new password, a disabled user or a lost role counts at once on all nodes. A logout ends this login alone, a new password all others of the user. Administrators see all logins and can end each. Only `GET /api/session` extends a login: the web application calls it while it is used, but not at the same time as a change of the password or the two-factor login.
*   **Guessing.** After 5 wrong passwords or codes a user is locked out for 5 minutes. A client address is limited too, per node; behind a reverse proxy its address comes from `X-Forwarded-For` (or `Forwarded`), which is believed only from the same machine and from `Smp:TrustedProxies`. The proxy must set or append this header itself, as it does with the protocol: what a client wrote alone must not reach the server. If the proxy is not listed, all users share its limit.
*   **Calls from other sites.** Every call that changes something needs the header `X-Xena-Smp` with any value, which a page of another site can not send.
*   **Errors** are `{"status": 409, "errors": [{"code": "DuplicateUserName", "message": "..."}]}`. An error of a form has a `field` too, such as `entities[0].names[1].name`, and all of them are told at once. A change of a record needs the `version` that was read with it; when someone else has changed it since, the answer is 409 `Outdated`.
*   The last administrator who can log in can not be deleted, disabled or taken out of the administrators, and nobody can delete or disable the own user. The own password and two-factor login are changed, and API tokens are made, only with the current password.

### Several nodes

Run any number of nodes on one database and one Garnet behind a load balancer. Each node keeps the public data in its memory and in Garnet, and every change is announced to all nodes over Garnet, after it is committed. A read that started before a change can not put the old data back: the node drops what it read when a change arrives meanwhile, and every change is announced a second time a moment later. If Garnet can not be reached, the nodes read from the database and keep working. A signed response is made once for all nodes: it is kept in Garnet beside the data of its participant, at most 200 of each participant, and is used only for the same data, certificate and configuration. The keys of ASP.NET Core Data Protection are in the database, so that a login is valid on every node. They are stored as they are: whoever can read the database can read them, so protect the database and its backups like the signing key.

A node with `Smp:ReadOnly` may use a replica of the database that lags behind, and a user of the database who may only read. It never changes the database, also not at its start: when the database is empty or not up to date, it refuses to start until a node without `Smp:ReadOnly` has migrated it. It keeps what it reads in its memory only and writes nothing to Garnet, but it drops what other nodes change. It hears of changes only over Garnet, so give it one when other nodes have one. When the replica gets a change later than the second announcement (`Smp:Cache:SecondInvalidationDelay`, 2 seconds), the node may answer with the old data until its memory expires (`Smp:Cache:MemoryDuration`, 1 minute). Without Garnet that is so after every change. Credentials, which only the custom properties ask for there, are checked without noting the use of the token.

## Building and testing

You need the .NET 11 SDK, Node.js 22.12 or later, a PostgreSQL and a PgBouncer in front of it (`tests/pgbouncer` has its configuration). The tests start their own Garnet. They make a database for each test and drop it again; by default they connect as `postgres` with the password `postgres` to PostgreSQL on `localhost:5432` (to make the databases) and to PgBouncer on `localhost:6432` (everything else). Others are given in `XENA_SMP_TEST_POSTGRES` and `XENA_SMP_TEST_PGBOUNCER`:

```bash
docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=postgres postgres:18
(cd tests/pgbouncer && pgbouncer -d pgbouncer.ini)
export XENA_SMP_TEST_POSTGRES="Host=localhost;Port=5432;Username=postgres;Password=postgres"
export XENA_SMP_TEST_PGBOUNCER="Host=localhost;Port=6432;Username=postgres;Password=postgres"
dotnet test
```

The web application has unit tests and tests in a browser, on the built server with the database `xena_smp_e2e`:

```bash
dotnet build
cd src/Xena.Smp.Server/ClientApp
npm test
npx playwright install chromium
npm run e2e
```

## Licence

Xena.Smp is licensed under the [Apache License 2.0](LICENSE). The files ported from the core library of phoss-SMP (`phoss-smp-backend`) stay under the [Mozilla Public License 2.0](LICENSE-MPL-2.0); each says so in its header. See [NOTICE](NOTICE).

phoss-SMP is the work of [Philip Helger](https://github.com/phax) and its contributors. Xena.Smp is not affiliated with them.
