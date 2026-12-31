# Port plan: database, cache, OpenTelemetry

What is still to do so that Xena.Smp keeps its data as phoss-SMP does, and caches and is monitored as the fork of phoss-SMP. The other parts of the port are in the [status](../README.md#status) of the README.

Two sources:

- **phoss-SMP** is [phax/phoss-smp](https://github.com/phax/phoss-smp), with the PostgreSQL scripts V1 to V42.
- **The fork** is phoss-SMP with what phoss-SMP itself does not have: Access Points (added to its script V38), the cache of responses on Redis or Garnet, and OpenTelemetry.

Order: the database first, before more users, tokens or logins are stored in tables that go away. The cache does not depend on it.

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

Done, see [OpenTelemetry](../README.md#opentelemetry) in the README. Still to do:

- [ ] Spans for the calls to the SML and to the Peppol Directory, together with these parts.
