[![License: Apache 2.0](https://img.shields.io/badge/license-Apache--2.0-blue)](https://www.apache.org/licenses/LICENSE-2.0) [![License: MPL 2.0](https://img.shields.io/badge/core-MPL--2.0-blue)](https://www.mozilla.org/en-US/MPL/2.0/) [![CI](https://github.com/vrbyjimmy/Xena.Smp/actions/workflows/ci.yml/badge.svg)](https://github.com/vrbyjimmy/Xena.Smp/actions/workflows/ci.yml)

# Xena.Smp

**A Service Metadata Publisher (SMP) for Peppol and OASIS BDXR networks on .NET, a port of [phoss-SMP](https://github.com/phax/phoss-smp).**

An SMP tells the senders of an eDelivery network where a participant receives documents: which document types and processes it supports, the URL of its access point and the certificate to encrypt for.

> **The port is in progress.** The domain model, the PostgreSQL storage and its managers are done. The server, its REST API and the administration are not there yet, see [Status](#status). Do not run it as an SMP yet.

---

## What it is

*   **PostgreSQL only, through Entity Framework Core.** phoss-SMP can keep its data in XML files, MongoDB or five SQL databases; Xena.Smp has one storage. The tables and columns are those of phoss-SMP on PostgreSQL, so that an existing database can be taken over (planned).
*   **Access Points as records of their own.** An endpoint can reference an Access Point instead of keeping a URL and a certificate itself. A new certificate or URL is then changed once and holds for every participant. This extension comes from the [fork of phoss-SMP](https://github.com/vrbyjimmy/phoss-smp).
*   **ASP.NET Core Identity** for the users of the administration, with two-factor authentication (TOTP), and tokens for the REST API.
*   **Several nodes** (planned): any number of servers on one database, with a distributed cache on [FusionCache](https://github.com/ZiggyCreatures/FusionCache) and [Garnet](https://github.com/microsoft/garnet).
*   **Administration in Vue 3 and TypeScript** (planned).

## Status

| Part | State |
| --- | --- |
| Domain model: service groups, service information, redirects, business cards, Access Points, transport profiles, SMLs, participant migrations, settings | done |
| PostgreSQL schema (EF Core migrations), managers, audit trail | done |
| Public REST API: Peppol SMP 1, OASIS BDXR SMP 1.0 and 2.0, signed responses | planned |
| Multi-node operation with a distributed cache (FusionCache, Garnet) | planned |
| Writing REST API, Access Point REST API, import and export | planned |
| SML registration, Peppol Directory, participant migration between SMPs | planned |
| Logins, roles, TOTP, API tokens | tables done, the rest planned |
| Administration (Vue 3) and Docker image | planned |
| Taking over a phoss-SMP database | planned |

## Projects

*   `src/Xena.Smp.Core`: the domain model, without a database.
*   `src/Xena.Smp.Data`: the EF Core model, its migrations and the managers that read and change the data.
*   `tests/Xena.Smp.Tests`: tests on a real PostgreSQL.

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

## Building and testing

You need the .NET 11 SDK and a PostgreSQL. The tests make a database for each test and drop it again; by default they connect to `localhost:5432` as `postgres` with the password `postgres`. Another server is given in `XENA_SMP_TEST_POSTGRES`:

```bash
docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=postgres postgres:18
export XENA_SMP_TEST_POSTGRES="Host=localhost;Port=5432;Username=postgres;Password=postgres"
dotnet test
```

## Licence

Xena.Smp is licensed under the [Apache License 2.0](LICENSE). The files ported from the core library of phoss-SMP (`phoss-smp-backend`) stay under the [Mozilla Public License 2.0](LICENSE-MPL-2.0); each says so in its header. See [NOTICE](NOTICE).

phoss-SMP is the work of [Philip Helger](https://github.com/phax) and its contributors. Xena.Smp is not affiliated with them.
