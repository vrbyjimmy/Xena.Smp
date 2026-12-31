# Port plan: database, cache, OpenTelemetry

What is still to do so that Xena.Smp keeps its data as phoss-SMP does, and caches and is monitored as the fork of phoss-SMP. The other parts of the port are in the [status](../README.md#status) of the README.

Two sources:

- **phoss-SMP** is [phax/phoss-smp](https://github.com/phax/phoss-smp), with the PostgreSQL scripts V1 to V42.
- **The fork** is phoss-SMP with what phoss-SMP itself does not have: Access Points (added to its script V38), the cache of responses on Redis or Garnet, and OpenTelemetry.

Order: the database first, before more users, tokens or logins are stored in tables that go away. The cache and OpenTelemetry do not depend on it.

## 1. The same database structure

**Rule: the tables, columns, types, defaults, keys, foreign keys and indexes are those of phoss-SMP on PostgreSQL, with the Access Points of the fork.** Xena.Smp starts on a database of phoss-SMP or of the fork; only what that database lacks is added. A new column or table of phoss-SMP is taken over as it is; Xena.Smp adds none of its own to the tables of phoss-SMP.

The only tables beside those of phoss-SMP are the housekeeping of .NET, which phoss-SMP ignores: `__EFMigrationsHistory` (the counterpart of `flyway_schema_history`) and `smp_data_protection_key` (logins valid on every node).

### Differences today

Found by creating both schemas in PostgreSQL (the scripts V1 to V42 with the Access Points of the fork, and the migrations of Xena.Smp) and comparing the catalogs. Port part 3 does not change the schema.

| Object | phoss-SMP | Xena.Smp today | To do |
| --- | --- | --- | --- |
| Users | `smp_secuser` | `AspNetUsers`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens` | use `smp_secuser`, drop the others |
| Roles and user groups | `smp_secrole`, `smp_secusergroup` (`userids`, `roleids`) | `AspNetRoles`, `AspNetRoleClaims`, `AspNetUserRoles` | use the tables of phoss-SMP, drop the others |
| API tokens | `smp_secusertoken` (`accesstokens` as JSON) | `smp_api_token` | use `smp_secusertoken`, drop `smp_api_token` |
| Two-factor logins | `smp_sectotp` | `AspNetUserTokens` | use `smp_sectotp` |
| Settings of a user | `smp_secusersetting` | missing | add |
| Sessions of Tomcat | `tomcat_sessions` | missing | add, stays empty |
| Foreign keys of service groups, metadata, processes, endpoints, redirects, owners | `ON UPDATE CASCADE ON DELETE CASCADE` | `ON DELETE CASCADE` | add `ON UPDATE CASCADE` |
| `smp_endpoint.accesspointid` | index only (fork) | foreign key to `smp_access_point` | remove the foreign key |
| `smp_endpoint.id` | `DEFAULT ''` | no default | add the default |

### Steps

- [ ] **Migration.** There is no release yet, so the migrations are replaced by one new `InitialCreate` with the structure of phoss-SMP. `ON UPDATE CASCADE`, which EF Core does not have, is written by hand in the migration.
- [ ] **Access Point in use.** Without the foreign key, deleting an Access Point and saving an endpoint that references it must lock the row of the Access Point, so that no endpoint is left with an Access Point that is gone.
- [ ] **Identity on the tables of phoss-SMP.** ASP.NET Core Identity stays, with own stores (`IUserStore`, `IUserPasswordStore`, `IUserEmailStore`, `IUserSecurityStampStore`, `IUserRoleStore`, `IUserTwoFactorStore`, `IUserAuthenticatorKeyStore`, `IUserTwoFactorRecoveryCodeStore`, `IUserLockoutStore`, `IRoleStore`). A user has a role through its user groups. Rows with `deletedt` are deleted users.
- [ ] **What the tables do not have.** `smp_secuser` has `failedlogins` but no end of a lockout, no security stamp and no concurrency stamp. They go into `attrs`, the column of phoss-SMP for further attributes (a JSON object with text values); attributes Xena.Smp does not know are kept.
- [ ] **Passwords.** `pwalgo`, `pwsalt`, `pwhash` as in phoss-SMP, by an own `IPasswordHasher`: verify `PBKDF2_SHA256_100000_48`, `PBKDF2_SHA256_1000_48` and the old `PBKDF2_1000_48` (SHA-1), create `PBKDF2_SHA256_100000_48`. Users keep their passwords. Tested with hashes made by phoss-SMP.
- [ ] **API tokens.** Tokens of phoss-SMP go on working (`token`, `notbefore`, `notafter`, `revocation` in `accesstokens`). phoss-SMP stores the token itself, readable for everyone who can read the database; Xena.Smp stores the SHA-256 of a new token in the same field, marked as a hash, and accepts both. phoss-SMP would not accept such a token; that is fine, as the two never run on one database at the same time.
- [ ] **Two-factor logins.** Secret, last used time slot and hashes of the recovery codes in the format of phoss-SMP (SHA-512 as hex, one per line), so that nobody has to enrol again. The authenticator provider of ASP.NET Core Identity does not record the used time slot: an own token provider refuses a code that was used before.
- [ ] **Owners.** `smp_ownership.username` has the ID of the user, as in phoss-SMP since V15.
- [ ] **Time zone.** phoss-SMP stores local time of `smp.timezone` (default `UTC`), Xena.Smp stores UTC. Add `Smp:TimeZone` with the same default and meaning.
- [ ] **Taking over a database**, when `flyway_schema_history` exists and `__EFMigrationsHistory` does not. V41 must be applied successfully. What is there decides, not the version: V38 has the same number in phoss-SMP and in the fork, but only the one of the fork creates the Access Points.
  - From phoss-SMP: add `smp_access_point`, `smp_endpoint.accesspointid` with its index, and allow `endpointreference` and `certificate` of an endpoint to be empty.
  - Without V42: add `id` and the primary key to `smp_sys_message` and `smp_sys_migration`.
  - Add the two tables of .NET, compare the structure, and record `InitialCreate` as applied without running it. Any other difference stops the start with a list of the differences and changes nothing. Indexes are compared by their columns, not their names, and additional ones are allowed: V38 of the fork itself keeps an index of another name.
  - Record the predefined data (`xena-smp-predefined-data` in `smp_sys_migration`) as created too, else transport profiles and SMLs that an administrator deleted come back.
- [ ] **Read-only nodes** (`Smp:ReadOnly`) never migrate; they refuse to start when a migration is pending, as phoss-SMP does.

### Tests

- [ ] The expected schema comes from the PostgreSQL scripts of phoss-SMP themselves and the Access Points of the fork: the test applies them to one database, the EF Core migrations to another, and compares columns, defaults, keys, foreign keys and indexes. Of its Java migrations only V15 changes the structure (it drops `smp_user` and its foreign key); the test does the same.
  Today's `phoss-smp-columns.txt` is not enough: it has only columns and leaves out the user tables.
- [ ] No table exists beside those of phoss-SMP and the two named above.
- [ ] A database filled by phoss-SMP and one filled by the fork, each with and without V42, are taken over: deleted transport profiles stay deleted; password login, API token, two-factor login, owners and signed responses work.

## 2. The cache as in the fork

phoss-SMP has no such cache; it comes from the fork.

The design is already the same: memory of the node first, Garnet (or Redis) shared by all nodes second, changes announced over Garnet, the database when Garnet is away. FusionCache takes the place of JetCache.

| | The fork | Xena.Smp today | To do |
| --- | --- | --- | --- |
| First level | Caffeine | FusionCache in memory | - |
| Second level, messages | Redis or Garnet, Pub/Sub | Garnet or Redis, backplane | - |
| What is cached | the bytes of the responses, signed ones included, one entry per participant | the data of the participant in both levels; signed bytes only in the memory of the node | keep signed bytes in Garnet too |
| Read-only node | memory only, never writes to Redis or announces anything, still listens to changes | reads and writes Garnet | do as the fork |
| Limits | at most 1 hour, 1000 participants per cache, 200 responses per participant | 30 min in Garnet, 1 min in memory, 100 000 values; signed responses without a limit | limit signed responses per participant to 200 |
| Change of one participant | drops the participant on all nodes | the same, repeated after 2 s | - |
| Access Point or bulk change | drops every participant | new epoch, drops everything at once | - |
| New signing key | drops every participant | loaded at start only | thumbprint of the certificate in the key of each signed response |

- [ ] **Signed responses in Garnet**: an entry per participant beside its data, with at most 200 document types, dropped together with the data. Today every node signs every response again, and again each time its memory copy expires (1 min); the fork signs once for all nodes. The REST type, the thumbprint of the signing certificate and the BDXR 2 MimeCode and TypeCode of certificates are part of the key of a response inside the entry, not of the key of the entry: nodes with another configuration never share a response, and one removal still drops the responses of all of them.
- [ ] **A signed response belongs to the data it was made of.** The guard against a read that started before a change must cover it as well.
- [ ] **Read-only nodes** may read a replica that lags behind. They keep values in memory only and never write to Garnet, but receive the invalidations and the epoch. That includes the epoch itself: `SmpCacheEpoch` raises and publishes it also from its poll every 10 s, which a read-only node must not do.
- [ ] Tests with two nodes and Garnet: signed once for both nodes; a change drops the signed response on both; a read-only node writes nothing to Garnet and still drops what another node changed; another certificate never gets the old response.

Kept as they are, better than in the fork: the generation guard and the second invalidation, the epoch, the short memory of unknown participants, and data instead of `Last-Modified` in the key.

## 3. OpenTelemetry as in the fork

phoss-SMP has no OpenTelemetry; it comes from the fork.

The fork sends traces and metrics by OTLP over gRPC to a collector on the same machine. Xena.Smp has nothing yet.

### What stays the same

So that existing dashboards go on working with only another `service.name`:

- Metrics `http.server.request.duration` (histogram, seconds, buckets 0.005 to 10), `http.server.request.count` and `http.server.active_requests` (unit `{request}`), sent every 30 s.
- Attributes of the duration and the count: `http.request.method`, `http.route`, `http.response.status_code` and, for an exception or a status of 500 and above, `error.type`.
- `http.route` is the template, e.g. `/{ServiceGroupId}/services/{DocumentTypeId}`, never the path of the request. In the metrics every 404 is `not-found`, whatever its path; any other answer of an unknown path is `other`. The span keeps the template. There are at most 200 values. Identifiers of participants in it would make an endless number of time series.
- Resource: `service.name` from the configuration, `service.version`, and `service.instance.id` as `host:process id`. All nodes share the name, so without the instance their counters overwrite each other.
- One server span per request, `{method} {route}`; status `Error` from 500 on.
- Telemetry never breaks a request or the start of the server.

### Steps

- [ ] Packages: `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Runtime`, `Npgsql.OpenTelemetry`, `ZiggyCreatures.FusionCache.OpenTelemetry`. The FusionCache and Npgsql ones in the version of their library. The instrumentation of StackExchange.Redis has no stable release; FusionCache reports the calls to Garnet.
- [ ] **Settings** `Smp:OpenTelemetry`: `Enabled` (default `false`), `ServiceName` (default `xena-smp`), `Endpoint` (default `http://localhost:4317`), `MetricsInterval` (default 30 s). The standard `OTEL_*` variables work too: a value set in `Smp:OpenTelemetry` goes first, then the variable, then the default.
- [ ] **Route.** ASP.NET Core sets `http.route` only for endpoints of its routing, and the REST API is answered by middleware. The middleware therefore sets the template of the matched query on the metrics (`IHttpMetricsTagsFeature`) and on the span, and renames the span. An endpoint of the routing already has the attribute and must not get it twice.
- [ ] **Metrics.** Duration and active requests are those of ASP.NET Core, with views: the duration keeps only the attributes above, the active requests none, as in the fork. `http.server.request.count` is not a metric of ASP.NET Core: an own counter with the same attributes.
- [ ] **Traces**: requests, PostgreSQL, cache, and own spans for signing, SML and Peppol Directory calls, import, export and bulk changes. No SQL parameters, tokens, passwords or request bodies in a span.
- [ ] **Logs** by OTLP, linked to the trace. The fork configures a log appender for it, but no provider that exports the logs.
- [ ] **Trace context** (`traceparent`) of the caller is continued. The fork reads the headers, but registers no propagator, so its traces always start anew.
- [ ] **Cache metrics**: hits and misses of both levels, invalidations, and whether Garnet is reachable.
- [ ] `/ping` and `/smp-ready` make no spans; their metrics stay.
- [ ] README: settings and an example with a collector.

### Tests

With the in-memory exporter:

- [ ] Names, units, attributes and buckets as listed above.
- [ ] Two participants give one `http.route`; 404, unknown path, exception and 500 as described.
- [ ] Two nodes have different `service.instance.id`.
- [ ] A `traceparent` is continued.
- [ ] No collector: the server starts and answers.
- [ ] No token or password in any span or log.
