[![License: Apache 2.0](https://img.shields.io/badge/license-Apache--2.0-blue)](https://www.apache.org/licenses/LICENSE-2.0) [![License: MPL 2.0](https://img.shields.io/badge/core-MPL--2.0-blue)](https://www.mozilla.org/en-US/MPL/2.0/) [![CI](https://github.com/vrbyjimmy/Xena.Smp/actions/workflows/ci.yml/badge.svg)](https://github.com/vrbyjimmy/Xena.Smp/actions/workflows/ci.yml)

# Xena.Smp

**A Service Metadata Publisher (SMP) for Peppol and OASIS BDXR networks on .NET, a port of [phoss-SMP](https://github.com/phax/phoss-smp).**

An SMP tells the senders of an eDelivery network where a participant receives documents: which document types and processes it supports, the URL of its access point and the certificate to encrypt for.

> **The port is in progress.** The storage, the public read REST API with signed responses and the multi-node cache are done. Writing the data (REST API and administration) is not there yet, see [Status](#status). Do not run it as an SMP yet.

---

## What it is

*   **PostgreSQL only, through Entity Framework Core.** phoss-SMP can keep its data in XML files, MongoDB or five SQL databases; Xena.Smp has one storage. The tables and columns are those of phoss-SMP on PostgreSQL, so that an existing database can be taken over (planned).
*   **Access Points as records of their own.** An endpoint can reference an Access Point instead of keeping a URL and a certificate itself. A new certificate or URL is then changed once and holds for every participant. This extension comes from the [fork of phoss-SMP](https://github.com/vrbyjimmy/phoss-smp).
*   **ASP.NET Core Identity** for the users of the administration, with two-factor authentication (TOTP), and tokens for the REST API.
*   **Several nodes**: any number of servers on one database, with a distributed cache on [FusionCache](https://github.com/ZiggyCreatures/FusionCache) and [Garnet](https://github.com/microsoft/garnet).
*   **Administration in Vue 3 and TypeScript** (planned).

## Status

| Part | State |
| --- | --- |
| Domain model: service groups, service information, redirects, business cards, Access Points, transport profiles, SMLs, participant migrations, settings | done |
| PostgreSQL schema (EF Core migrations), managers, audit trail | done |
| Identifiers of Peppol, OASIS BDXR 1 and 2, DBNAlliance and simple | done |
| Public REST API: Peppol SMP 1, OASIS BDXR SMP 1.0 and 2.0, signed responses, HTTP caching | done |
| Multi-node operation with a distributed cache (FusionCache, Garnet), Data Protection keys in PostgreSQL | done |
| Writing REST API, Access Point REST API, import and export | planned |
| SML registration, Peppol Directory, participant migration between SMPs | planned |
| Logins, roles, TOTP, API tokens | tables done, the rest planned |
| Administration (Vue 3) and Docker image | planned |
| The same database structure as phoss-SMP with the Access Points of the fork, also for users, roles, tokens and two-factor logins; taking over a phoss-SMP database | [planned](docs/port-plan.md#1-the-same-database-structure) |
| Cache as in the fork of phoss-SMP: signed responses shared in Garnet, read-only nodes that never write to it | [planned](docs/port-plan.md#2-the-cache-as-in-the-fork) |
| OpenTelemetry as in the fork of phoss-SMP: traces, metrics and logs by OTLP | [planned](docs/port-plan.md#3-opentelemetry-as-in-the-fork) |

## Projects

*   `src/Xena.Smp.Core`: the domain model, without a database.
*   `src/Xena.Smp.Data`: the EF Core model, its migrations and the managers that read and change the data.
*   `src/Xena.Smp.Server`: the ASP.NET Core server with the public REST API and the cache.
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

`src/Xena.Smp.Server` migrates the database at start-up and answers the public queries of the configured specification:

| Query | Peppol SMP 1 and OASIS BDXR SMP 1 | OASIS BDXR SMP 2 |
| --- | --- | --- |
| Service group | `GET /{participant}` | `GET /bdxr-smp-2/{participant}` |
| Service metadata (signed) | `GET /{participant}/services/{document type}` | `GET /bdxr-smp-2/{participant}/services/{document type}` |
| Complete service group | `GET /complete/{participant}` | - |
| Business card | `GET /businesscard/{participant}` | `GET /businesscard/{participant}` |

`HEAD` of the first two is answered when HTTP caching is on. The settings are in `appsettings.json` or in environment variables (`Smp__RestType=bdxr2`):

| Setting | Default | Meaning |
| --- | --- | --- |
| `ConnectionStrings:Smp` | | The PostgreSQL database. |
| `ConnectionStrings:Garnet` or `Smp:Cache:Garnet` | empty | Garnet (or Redis), e.g. `garnet:6379`. Empty: each node caches in its memory alone. |
| `Smp:IdentifierType` | `peppol` | `peppol`, `peppol-lax`, `simple`, `bdxr1`, `bdxr2` or `dbnalliance`. |
| `Smp:RestType` | `peppol` | `peppol`, `bdxr` (OASIS BDXR SMP 1) or `bdxr2`. |
| `Smp:PublicUrl`, `Smp:PublicUrlMode` | empty, `default` | The URL in the responses: the configured one with the path of the application (`https://smp.example.org/smp`), or built by `request`, `x-forwarded-header`, `forwarded-header`. |
| `Smp:ForceRoot` | `false` | Leave the path of the application out of the URLs built from the request (behind a proxy that strips it). |
| `Smp:Keystore:Path`, `Password`, `KeyAlias` | | The PKCS#12 file with the signing key; the alias is the name of the entry (or the common name of its certificate). A PEM certificate with `PrivateKeyPath` works too. |
| `Smp:Rest:HttpCacheMaxAge`, `HttpCacheETag`, `HttpCacheLastModified` | off | HTTP caching of the responses. |
| `Smp:Rest:PayloadOnError` | `true` | Tell the reason of an error in the body. |
| `Smp:Cache:Duration`, `MemoryDuration` | 30 min, 1 min | How long a value stays in Garnet and in the memory of a node. |
| `Smp:Cache:MissDuration`, `MaxMemoryEntries` | 10 s, 100 000 | How long a node remembers an unknown participant (in memory only), and how many values a node keeps. |

### Several nodes

Run any number of nodes on one database and one Garnet behind a load balancer. Each node keeps the public data in its memory and in Garnet, and every change is announced to all nodes over Garnet, after it is committed. A read that started before a change can not put the old data back: the node drops what it read when a change arrives meanwhile, and every change is announced a second time a moment later. If Garnet can not be reached, the nodes read from the database and keep working. The keys of ASP.NET Core Data Protection are in the database, so that a login is valid on every node. They are stored as they are: whoever can read the database can read them, so protect the database and its backups like the signing key.

## Building and testing

You need the .NET 11 SDK and a PostgreSQL. The tests start their own Garnet. They make a database for each test and drop it again; by default they connect to `localhost:5432` as `postgres` with the password `postgres`. Another server is given in `XENA_SMP_TEST_POSTGRES`:

```bash
docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=postgres postgres:18
export XENA_SMP_TEST_POSTGRES="Host=localhost;Port=5432;Username=postgres;Password=postgres"
dotnet test
```

## Licence

Xena.Smp is licensed under the [Apache License 2.0](LICENSE). The files ported from the core library of phoss-SMP (`phoss-smp-backend`) stay under the [Mozilla Public License 2.0](LICENSE-MPL-2.0); each says so in its header. See [NOTICE](NOTICE).

phoss-SMP is the work of [Philip Helger](https://github.com/phax) and its contributors. Xena.Smp is not affiliated with them.
