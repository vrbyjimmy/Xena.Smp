# Port plan: database, cache, OpenTelemetry

What is still to do so that Xena.Smp keeps its data as phoss-SMP does, and caches and is monitored as the fork of phoss-SMP. The other parts of the port are in the [status](../README.md#status) of the README.

Two sources:

- **phoss-SMP** is [phax/phoss-smp](https://github.com/phax/phoss-smp), with the PostgreSQL scripts V1 to V42.
- **The fork** is phoss-SMP with what phoss-SMP itself does not have: Access Points (added to its script V38), the cache of responses on Redis or Garnet, and OpenTelemetry.

The structure of the database, with users, roles, tokens and two-factor logins, is done. So is taking over a database. The cache is left.

## 1. The same database structure

**Rule: the tables, columns, types, defaults, keys, foreign keys and indexes are those of phoss-SMP on PostgreSQL, with the Access Points of the fork.** Xena.Smp is to start on a database of phoss-SMP or of the fork; only what that database lacks is added. A new column or table of phoss-SMP is taken over as it is; Xena.Smp adds none of its own to the tables of phoss-SMP.

The only tables beside those of phoss-SMP are the housekeeping of .NET, which phoss-SMP ignores: `__EFMigrationsHistory` (the counterpart of `flyway_schema_history`) and `smp_data_protection_key` (logins valid on every node).

### Steps

- [x] **Migration.** There is no release yet, so the migrations are replaced by one new `InitialCreate` with the structure of phoss-SMP. `ON UPDATE CASCADE`, which EF Core does not have, is written by hand in the migration.
- [x] **Access Point in use.** There is no foreign key, as in the fork. Deleting an Access Point locks the endpoints of all nodes for the transaction and refuses while one uses it; saving an endpoint checks under the same lock that its Access Point exists.
- [x] **Identity on the tables of phoss-SMP.** ASP.NET Core Identity stays, with own stores (`SmpUserStore`, `SmpRoleStore`). A user has a role through its user groups. Rows with `deletedt` are deleted users; their login names stay taken. phoss-SMP takes the members of the user group `ugadmin` for administrators and has no role for it: Xena.Smp adds the role `radmin` ("Administrator") to that group. The tables can not keep login names unique, so users, user groups and roles are changed by one transaction at a time in the whole cluster.
- [x] **What the tables do not have.** `smp_secuser` has `failedlogins` but no end of a lockout, no security stamp and no concurrency stamp. They go into `attrs`, the column of phoss-SMP for further attributes (a JSON object with text values); attributes Xena.Smp does not know are kept.
- [x] **Passwords.** `pwalgo`, `pwsalt`, `pwhash` as in phoss-SMP, by an own `IPasswordHasher`: verifies `PBKDF2_SHA256_100000_48`, `PBKDF2_SHA256_1000_48` and the old `PBKDF2_1000_48` (SHA-1) and `SHA-512` (without salt), creates `PBKDF2_SHA256_100000_48`, to which an old hash is changed at the next login. Users keep their passwords. Tested with hashes made by the libraries of phoss-SMP.
- [x] **API tokens.** Tokens of phoss-SMP go on working (`token`, `notbefore`, `notafter`, `revocation` in `accesstokens`). phoss-SMP stores the token itself, readable for everyone who can read the database; Xena.Smp stores the SHA-256 of a new token in the same field, marked with `{SHA-256}` in front, and accepts both. The last use is kept in `attrs`. phoss-SMP would not accept such a token; that is fine, as the two never run on one database at the same time.
- [x] **Two-factor logins.** Secret, last used time slot and hashes of the recovery codes in the format of phoss-SMP (SHA-512 as hex, one per line), so that nobody has to enrol again. The authenticator provider of ASP.NET Core Identity does not record the used time slot: the own token provider (`SmpAuthenticatorTokenProvider`) refuses a code that was used before.
- [x] **Owners.** `smp_ownership.username` has the ID of the user, as in phoss-SMP since V15.
- [x] **Time zone.** phoss-SMP stores local time of `smp.timezone` (default `UTC`); `Smp:TimeZone` has the same default and meaning. It holds for the columns, the times inside of the texts of jobs and API tokens, and dates and times without a zone in requests. Only `smp_service_group.lastmoddt` is always UTC, as in phoss-SMP.
- [x] **Taking over a database** (`PhossDatabaseTakeover`), when `flyway_schema_history` exists and `InitialCreate` is not recorded. V38 must be applied and nothing may have failed: the newest release of phoss-SMP (8.8.1) has V39, V40 to V42 are in none yet. What is there decides, not the version: V39 is an empty script in phoss-SMP and creates the Access Points in the fork.
  - Without V40 to V42: add `smp_service_group.lastmoddt`, `smp_sectotp.confdt` and `smp_secusersetting`.
  - From phoss-SMP: add `smp_access_point`, `smp_endpoint.accesspointid` with its index, and allow `endpointreference` and `certificate` of an endpoint to be empty.
  - Without V42: add `id` and the primary key to `smp_sys_message` and `smp_sys_migration`.
  - Add the two tables of .NET, compare the structure with the tables `InitialCreate` makes (as temporary tables), and record `InitialCreate` as applied without running it. Any other difference stops the start with a list of the differences and changes nothing. Indexes are compared by their columns, not their names, and additional ones are allowed.
  - phoss-SMP uses the schema `smp` by default. When its tables are in another schema than the one the connection uses, the start stops and says how to set `search_path`, instead of making an empty SMP beside them.
  - Record the predefined data (`xena-smp-predefined-data` in `smp_sys_migration`) as created too, else transport profiles and SMLs that an administrator deleted come back.
- [ ] **Read-only nodes** (`Smp:ReadOnly`) never migrate; they refuse to start when a migration is pending, as phoss-SMP does.

### Tests

- [x] The expected schema comes from the PostgreSQL scripts of phoss-SMP themselves and the Access Points of the fork: the test applies them to one database, the EF Core migrations to another, and compares columns, defaults, keys, foreign keys and indexes. Of its Java migrations only V15 changes the structure (it drops `smp_user` and its foreign key); the test does the same.
- [x] No table exists beside those of phoss-SMP and the two named above.
- [x] Users, user groups, passwords, API tokens, two-factor logins and recovery codes with stored values made by the libraries of phoss-SMP work.
- [x] A database filled by phoss-SMP 8.8.1 and one filled by the fork, each with and without V40 to V42, are taken over: deleted transport profiles stay deleted; password login, API token, two-factor login, owners and signed responses work.
- [x] The answers of the REST API on both are those that phoss-SMP and the fork gave, for all three REST types (`PhossOutputTests`).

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

Done, see [OpenTelemetry](../README.md#opentelemetry) in the README, with spans for the calls to the SML and to the Peppol Directory.
