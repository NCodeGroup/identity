# NCode.Identity.OpenId.Host

A runnable ASP.NET Core reference host for the OpenID Connect + OAuth 2.0 library family. This document covers the
**local database environment**, **schema management**, the **purge/reset procedure**, and the **container image**.

## Database provider

The dev database is **PostgreSQL**, orchestrated by the Aspire AppHost
([ADR-1073](../../docs/decisions/1073-one-postgresql-database-holds-the-hosts-schema-and-key-ring-migrated-by-a-worker-and-drift-checked.md)). Run the stack through the
AppHost (not this project directly) so the database, migrations, and host come up in the right order:

```pwsh
dotnet run --project hosts/NCode.Identity.OpenId.LocalDev
```

The AppHost:

- starts a **Postgres container** (auto-detecting Docker or Podman) with a stable, named data volume
  (`ncode-identity-openiddb-data`) so data **persists across restarts**;
- runs the **migration worker** (`NCode.Identity.OpenId.Host.MigrationService`), which applies the Npgsql
  migrations for both contexts and then exits — a migration failure shows up as a **failed dashboard resource** that
  holds back the `api`, instead of crashing it;
- starts this `api` host, which assembles its connection from the runtime role's `OpenIdDatabase` parts that the
  AppHost hands it.

A container runtime (Docker Desktop or Podman) must be running when you launch the AppHost.

> Running this project **standalone** (without the AppHost) has no database connection
> (neither the `openiddb` connection string nor the `OpenIdDatabase` parts), so it falls back to an ephemeral
> **EF in-memory** database — convenient for a quick boot or for tests, but state does not survive restarts.

### One database holds everything

The single `openiddb` database holds the OpenID data, the **signing keys every tenant is provisioned with** (encrypted
under the tenants' master keys, which are rows of the same database), and the **DataProtection key ring** (cookies and
anti-forgery tokens; persisted via `PersistKeysToDbContext`, not a file under `App_Data/`). Because they live together,
one purge resets all of them consistently.

### Secret protection

Every stored secret, including the key ring, is encrypted under a key hierarchy whose root key lives **outside** the
database ([ADR-1235](../../docs/decisions/1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)).
A host without `LocalDevelopment:Enabled` refuses to start without a real root key, and a root key must never be
committed. The
`SecretProtection` section selects it (environment variables use `__`, for example
`SecretProtection__RootKeyProvider=local`):

| Setting                                           | Meaning                                                                                            |
|---------------------------------------------------|----------------------------------------------------------------------------------------------------|
| `SecretProtection:RootKeyProvider`                | Required: `local`, `aws-kms`, `azure-key-vault`, `google-cloud-kms`, `ephemeral` or another name   |
| `SecretProtection:RootKeyProviders:Local:KeyPath` | File with a base64url 32-byte key (the `local` provider)                                           |
| `SecretProtection:RootKeyProviders:Local:Key`     | The same key inline: local development and tests only                                              |
| `SecretProtection:Recovery:PublicKeyPath`         | Offline recovery RSA public key (PEM) that also wraps the keys                                     |
| `SecretProtection:Recovery:Disabled`              | `true` only to acknowledge running without a recovery key                                          |
| `SecretProtection:MasterKeys:RotationPeriod`      | How long an active master key lives before the background pass rotates it (default `365.00:00:00`) |
| `SecretProtection:MasterKeys:RefreshInterval`     | How long a replica keeps an owner's master keys in memory before it reads them again (`00:05:00`)  |
| `SecretProtection:MasterKeys:RetirementGrace`     | How long a retired master key is kept before it can be destroyed (default `30.00:00:00`)           |
| `SecretProtection:MasterKeys:MaintenanceInterval` | How often the background pass rotates, rewraps and destroys (default `1.00:00:00`)                 |
| `SecretProtection:MasterKeys:DestroyRetired`      | `false` keeps retired master keys for good (default `true`)                                        |

The setting is required: a host that leaves it unset stops when it starts, naming it. `ephemeral` keeps the root key in
memory, so it suits only local development and tests, and a host without `LocalDevelopment:Enabled` refuses it
([ADR-1370](../../docs/decisions/1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md)).

Further providers ship as packages that register themselves by name. The reference host registers the three below, and
each stays inert until `SecretProtection:RootKeyProvider` selects it. `aws-kms` takes
`SecretProtection:RootKeyProviders:AwsKms:KeyArn`, a key or alias ARN, and uses the AWS SDK's default credential chain.
`azure-key-vault` takes `SecretProtection:RootKeyProviders:AzureKeyVault:KeyId`, the identifier of an RSA key of 3072
bits or more in Key Vault or Managed HSM, with or without a version. It uses Azure.Identity's `DefaultAzureCredential`.
`google-cloud-kms` takes `SecretProtection:RootKeyProviders:GoogleCloudKms:KeyName`, the resource name of a symmetric
crypto key (`projects/<project>/locations/<location>/keyRings/<ring>/cryptoKeys/<key>`). It uses Google Application
Default Credentials. None of them reads a credential from configuration. The
[Helm chart](../../charts/ncode-identity-host/README.md) wires these settings for a deployment.

**Local development.** Nothing to do: on first run the AppHost writes one development root key to
`LocalApplicationData/NCode.Identity/LocalDev/root-key` (owner-only on Unix) and hands it to both OP instances it
starts, the `api` and the conformance instance, which share the one database. That key lives outside the repository.
`build/dev-db-reset.ps1` resets the database and keeps the key; to replace the key, stop the AppHost, delete the file
and reset the database together. A host started without the AppHost selects `ephemeral` in
`appsettings.Development.json`, and in `appsettings.Conformance.json` for the `Conformance` profile, which suits its
in-memory database: its stored secrets do not survive a restart. Both files set `LocalDevelopment:Enabled`, the one
switch that turns on the local inner-loop relaxations (the host environment's name relaxes nothing, and the `Production`
environment refuses the switch), and neither file is published with the image
([ADR-1370](../../docs/decisions/1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md)).
The server never discards or replaces a key it cannot
unprotect: a tenant whose keys were protected under another root key is not served, and its error says that the key
that protected them is missing or has changed
([ADR-1169](../../docs/decisions/1169-every-tenant-is-provisioned-with-a-persisted-key-for-each-configured-algorithm-it-uses.md)). Restore the root key, or
reset the database with it.

### Remote keys

A tenant's signing and encryption keys can be held in a key management service that signs every token and unwraps every
content key sent to the tenant, so the private key never leaves it. Each service has a remote-key provider package
(`NCode.Jose.Secrets.<Vendor>`) and a key-wrapper package (`NCode.Identity.Secrets.<Vendor>`). The server's
`AddConfiguration` registers each provider whose configuration section exists, validated when the host starts, and every
key wrapper. A tenant selects a registered provider through the tenant setting
`OpenId:Platform:Settings:tenant_key_provider` (`aws-kms`, `azure-key-vault` or `google-cloud-kms`). A provider
registered without its region, vault URI or key ring binds a key a KMS already holds and creates none:
`tenant_key_provider` cannot name it, and the sweep skips it.

| Setting                                                                | Meaning                                                                                                                                         |
|------------------------------------------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------|
| `SecretProtection:RemoteKeyProviders:AwsKms:Region`                    | AWS region in which keys are created; empty creates no keys, such as `us-west-2`                                                                |
| `SecretProtection:RemoteKeyProviders:AwsKms:TagPrefix`                 | Prefix of the tag keys of the keys the provider creates and lists, required with `Region`; NCode.Identity's is `ncode-identity`                 |
| `SecretProtection:RemoteKeyProviders:AwsKms:PendingWindowInDays`       | Days, 7 to 30, that AWS KMS waits before it deletes a destroyed key (default `30`)                                                              |
| `SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri`           | URI of the Key Vault or Managed HSM in which keys are created; empty creates no keys, such as `https://contoso.vault.azure.net`                 |
| `SecretProtection:RemoteKeyProviders:AzureKeyVault:TagPrefix`          | Prefix of the tag keys of the keys the provider creates and lists, required with `VaultUri`; NCode.Identity's is `ncode-identity`               |
| `SecretProtection:RemoteKeyProviders:AzureKeyVault:HardwareProtected`  | `false` creates software-protected keys (default `true`)                                                                                        |
| `SecretProtection:RemoteKeyProviders:GoogleCloudKms:KeyRing`           | Resource name of the key ring in which keys are created; empty creates no keys, `projects/<project>/locations/<location>/keyRings/<ring>`       |
| `SecretProtection:RemoteKeyProviders:GoogleCloudKms:LabelPrefix`       | Prefix of the label keys of the keys the provider creates and lists, required with `KeyRing`; NCode.Identity's is `ncode-identity`              |
| `SecretProtection:RemoteKeyProviders:GoogleCloudKms:HardwareProtected` | `false` creates software-protected keys (default `true`)                                                                                        |
| `SecretProtection:RemoteKeys:Deployment`                               | Derived from `Cell:Name`, the tag of the keys the cell creates and sweeps; an explicit value must equal it                                      |
| `SecretProtection:RemoteKeys:SweepEnabled`                             | `false` turns the orphaned-key sweep off (default `true`)                                                                                       |
| `SecretProtection:RemoteKeys:SweepInterval`                            | Time between sweeps (default one day)                                                                                                           |
| `SecretProtection:RemoteKeys:SweepGracePeriod`                         | Age a key reaches before the sweep may destroy it (default one day, between one hour and 365 days)                                              |

Each provider uses its SDK's default credential chain, and no credential is read from configuration. The server creates
sign-only or decrypt-only keys and destroys only the keys it created. The deployment's identity needs these permissions:

- AWS: `kms:CreateKey`, `kms:TagResource`, `kms:GetPublicKey`, `kms:Sign`, `kms:Decrypt`, `kms:DeriveSharedSecret`,
  `kms:ScheduleKeyDeletion`, `kms:DescribeKey`, `kms:ListKeys` and `kms:ListResourceTags`.
- Azure: the `Key Vault Crypto Officer` role on the vault.
- Google: `cloudkms.cryptoKeys.create` and `cloudkms.cryptoKeys.list`, and `cloudkms.cryptoKeyVersions.create`, `.list`,
  `.get`, `.viewPublicKey`, `.useToSign`, `.useToDecrypt` and `.destroy` on the key ring.

Scope the identity to the cell's keys: on AWS, condition `kms:ScheduleKeyDeletion` on
`aws:ResourceTag/ncode-identity:deployment` equal to the cell's name (`Cell:Name`), and `kms:CreateKey` and
`kms:TagResource` on `aws:RequestTag/ncode-identity:deployment` equal to it, so it creates and destroys only keys of its
cell (`kms:ListKeys` names no resource, and a bound key carries no such tag); on Azure, a role assignment cannot be
conditioned on a key's tags, so give each cell a vault of its own and a custom role without delete and purge; on
Google, a grant on a key ring covers every crypto key in it, so give each cell a key ring of its own.

The management API creates a tenant's key in a registered provider with `POST /api/tenants/{tenantId}/secrets/remote`
and binds a key that a provider already holds, once it proves it signs or decrypts, with
`POST /api/tenants/{tenantId}/secrets/remote/import`. See
[Remote keys](../../docs/capabilities/remote-keys.md#management-api).

### Master keys

Each tenant and the platform have one active master key. It rotates to a new version after
`SecretProtection:MasterKeys:RotationPeriod` or when an administrator rekeys through the management API
(`POST /api/tenants/{tenantId}/encryption-keys/rekey`, `POST /api/platform/encryption-keys/rekey`), the old
version retires, and a tenant's values, and a platform value that a registered protected-value source reports, are
rewrapped under the new version in the background. The platform's next version protects the Data Protection keys and
host data created afterwards, and an existing Data Protection key is never re-encrypted. A retired key is destroyed
once its grace has passed and no stored secret, grant payload, live Data Protection key or reported platform value
names it, so the platform's retired version stays while a live Data Protection key names it
([ADR-1407](../../docs/decisions/1407-a-master-key-rotates-its-data-keys-are-rewrapped-and-it-is-destroyed-once-unnamed.md)).

The host also runs one offline command from its own image, for a one-off Job (the Helm chart's
`secretProtection.rewrapJob` runs it): it rewraps every master key under the configured root key provider and recovery
public key, which moves the keys to a new root key provider or root key, and it replaces the recovery copies when the
recovery key pair changes
([ADR-1408](../../docs/decisions/1408-an-offline-host-command-rewraps-every-master-key-under-the-configured-root-and-recovery-keys.md)):

```sh
dotnet NCode.Identity.OpenId.Host.dll secret-protection rewrap [--recovery-private-key <file>] [--owner <type:id>] [--dry-run]
dotnet NCode.Identity.OpenId.Host.dll secret-protection rewrap-recovery [--recovery-private-key <file>] [--owner <type:id>] [--dry-run]
```

`rewrap` wraps each master key under the configured root key provider and, when a recovery public key is configured,
under it too. `rewrap-recovery` replaces only the recovery copies and needs a configured recovery public key. Each key
is unwrapped by the root key provider it names, which must stay registered and configured for the run, or from its
recovery copy when `--recovery-private-key` names the file of the recovery private key. The key is read from that file
and never from configuration, is held in memory that is zeroed when the command ends, and never reaches a serving
process. `--owner` limits the run to one owner such as `tenant:acme`, and `--dry-run` unwraps and verifies every key
without writing. The exit code is `0` when no key failed, `1` otherwise or when the configuration is invalid, and `2`
for a usage error. A run is repeatable.

### First administrator of a deployment

A deployed instance starts with no administrator. Its first one, the root global administrator, is created once
through setup, a wizard at `/setup` guarded by a one-time setup token
([ADR-1512](../../docs/decisions/1512-an-instance-is-set-up-once-through-a-one-time-setup-token-that-creates-a-root-global-administrator.md)).
Set `Setup__Token` (at least 32 characters) to choose the token. Without it, an uninitialized instance generates a
token, stores only its SHA-256 hash and logs it once at Warning level in one replica's log. `Setup__GeneratedTokenLifetime`
sets how long a generated token lives (default one hour, between one minute and 24 hours), and a restart issues a fresh
one. Browse to `https://<host>/setup/#token=<token>`: the fragment never reaches the server's logs or a `Referer`.
`/setup` answers 404 to a request that is not HTTPS, except a plain-HTTP request from a loopback address when
`LocalDevelopment:Enabled` is set, rate-limits its API to 10 requests per minute per
client IP address, and answers 404 for good once the instance is initialized.

The `setup` command runs the same setup with no browser and no token, so a Job can run it on every release. It reads
`Setup__Root__UserName`, `Setup__Root__Email`, `Setup__Root__Password` and the optional `Setup__Root__DisplayName` (the
account's `name` claim, which defaults to the user name; the wizard's root step asks for it as a required Display name,
and the chart reads it from the setup Secret's `setup.job.displayNameKey`), and exits `0` when it creates the root or
the instance is already initialized, `2` for a usage error and `1` when the creation fails:

```sh
dotnet NCode.Identity.OpenId.Host.dll setup
```

The Helm chart's opt-in `setup.job` runs it. [First use of a deployed instance](../../docs/first-deployed-instance.md)
walks the whole sequence.

### Offline commands

The host image runs these offline commands, each with the cell's schema-owner credentials as a one-off Job, and none
serves traffic:

| Command                                          | What it does                                                                                              |
|--------------------------------------------------|-----------------------------------------------------------------------------------------------------------|
| `setup`                                          | Creates the root administrator, as above                                                                  |
| `secret-protection rewrap`, `rewrap-recovery`    | Rewraps the master keys, as above                                                                         |
| `recover-admin`                                  | Creates or re-enables an administrator account from `Recovery__Admin__*` and grants it the cell's role    |
| `recover-sign-in`                                | Removes the values of the settings that block every sign-in and re-enables the sign-in surface            |
| `revoke-management-key <kid>`                    | Revokes a management signing key in the cell's own database                                               |
| `directory-client-jwks [--key-ring <name>]`      | Prints the public JWK Set of a cell's directory-client key ring                                           |

`recover-admin` and `recover-sign-in` run in the control-plane cell and in a workload cell that has a management tenant.
`recover-admin` reads `Recovery__Admin__UserName`, `__Password`, `__Email` and `__DisplayName`, and grants `GlobalAdmin` in the control-plane cell or `CellAdmin` in a workload cell. `recover-sign-in`
removes the anchor tenant's own values of the settings that can block every sign-in, and in the control-plane cell the
platform's values too, then re-enables the tenant's default local connection, the management console client and the
management resource server. Each logs and audits what it changes, and after its commit announces the change to the
running replicas, which take it up at once. The Helm chart's `recovery.*` values render each command as a Job, and
`recovery.revokeManagementKey.keyId` runs `revoke-management-key`
([Recovery](../../charts/ncode-identity-host/README.md#recovery)).

### Cells of a platform

A platform of more than one cell has a global directory, which runs from the `ncode-identity-directory` chart as a
release of its own, and a control-plane cell dedicated to the control-plane tenant
([ADR-1536](../../docs/decisions/1536-a-platforms-global-plane-is-a-standalone-directory-and-a-dedicated-control-plane-cell-and-every-other-cell-runs-and-is-managed-on-its-own.md)).
A host reaches the directory when `Directory:Url` is set, and it signs the assertion that authenticates its cell at the
directory's token endpoint with the keys of the key ring `Directory:KeyRing` names. No host image runs the directory.
On such a platform every management token is bound to a DPoP proof: the host refuses a management token sent under the
`Bearer` scheme or without a `cnf.jkt` confirmation, checks the proof's `htu` against `Cell:ManagementUrl` and accepts
each proof's `jti` once. A platform of one cell, with no `Directory:Url`, accepts both. The runbook is
[Run the cells of a platform](../../docs/platform-bootstrap.md#9-run-the-cells-of-a-platform), and
`Management.http` holds the requests of the cell, cell and revocation endpoints.

### Development credentials

The `BootstrapAdmin` client and the seeded `admin` account below are for development only, and a host without
`LocalDevelopment:Enabled` refuses `BootstrapAdmin`
([ADR-1044](../../docs/decisions/1044-the-management-api-authenticates-its-own-access-tokens-and-a-configured-client-bootstraps-the-first-globaladmin.md)).
A deployment creates its first administrator through `/setup`, above.

No development credential is committed
([ADR-1370](../../docs/decisions/1370-a-host-runs-the-deployment-posture-unless-configured-for-local-development-and-always-names-its-root-key-provider.md)).
On first run the AppHost writes `bootstrap-admin-secret` and `admin-password` beside `root-key` in
`LocalApplicationData/NCode.Identity/LocalDev` (`%LOCALAPPDATA%` on Windows, `~/.local/share` on Linux,
`~/Library/Application Support` on macOS) and hands them to the hosts. It also writes `mgmt-client.pem` and
`mgmt-dpop.pem`, the management console's client and DPoP keys, and hands the public key set of the client key to this
host's developer seed. Sign in to the management console at `https://localhost:5005` as `admin` with the text of
`admin-password`. The `bootstrap-admin` client authenticates with `client_secret_basic` and the text of
`bootstrap-admin-secret`, which the API reference prefills when `LocalDevelopment:Enabled` is set. Delete a file and
restart the AppHost to get a
new value; the developer seed updates the console's registered key on that start when `mgmt-client.pem` is the file
deleted.

A host run without the AppHost has no credential in its launch profiles, so set them in its user secrets (loaded in
Development only):

```pwsh
$secret = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
$encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($secret)).TrimEnd('=').Replace('+', '-').Replace('/', '_')
dotnet user-secrets set BootstrapAdmin:ClientSecret $encoded --project hosts/NCode.Identity.OpenId.Host
dotnet user-secrets set DeveloperInteractiveSeed:AdminPassword '<at least 15 characters>' --project hosts/NCode.Identity.OpenId.Host
```

`$secret` is the client secret to present. Without a value neither administrator is seeded. The `Conformance` profile
reads `BootstrapAdmin__ClientSecret` from the environment, because user secrets load only in Development.

The conformance seed's credentials are generated the same way ([#514](https://github.com/NCodeGroup/identity/issues/514)):
`appsettings.Conformance.json` lists the conformance clients and the `conformance-user` test user without a secret or
password. The AppHost and
[`build/conformance/Get-ConformanceSeedCredentials.ps1`](../../build/conformance/Get-ConformanceSeedCredentials.ps1)
write `conformance-secret-client`, `conformance-secret-client2`, `conformance-secret-client-secret-post` and
`conformance-user-password` to the same directory and hand them to the conformance OP as `ConformanceSeed__` environment
variables; each client secret's file text is the secret the client presents, and the password is the file's text.
Without them the seed skips those clients and the test user. To start the `Conformance` profile by hand, set them in the
shell first:

```pwsh
./build/conformance/Get-ConformanceSeedCredentials.ps1 -SetEnvironment
dotnet run --project hosts/NCode.Identity.OpenId.Host --launch-profile Conformance
```

## Schema management (EF Core migrations)

The schema is managed by **EF Core migrations**, not `EnsureCreated()`
([ADR-1073](../../docs/decisions/1073-one-postgresql-database-holds-the-hosts-schema-and-key-ring-migrated-by-a-worker-and-drift-checked.md)). The migrations live in the
host-owned **`NCode.Identity.OpenId.Host.Database`** project under `Migrations/OpenId` and
`Migrations/DeveloperDataProtection`; the published persistence library ships none.

- The **migration worker** applies pending migrations before the `api` starts — the `api` never applies schema itself.
- **Production** (any non-Development deployment) applies schema deliberately, once per release, before the rollout.
  The Helm chart runs the same worker from the host's image as a `pre-install` and `pre-upgrade` Job, and a failed
  migration stops the release before any pod changes
  ([ADR-1180](../../docs/decisions/1180-each-host-contexts-migrations-run-before-the-rollout-and-only-expand-the-schema.md)). Without the
  chart, run the worker the same way, or apply a generated idempotent script
  (`dotnet ef migrations script --idempotent`).

### Each context has one `InitialCreate` until the first stable release

Until the first stable release ([#535](https://github.com/NCodeGroup/identity/issues/535)), each context has one
migration, `InitialCreate`, which creates its whole model and changes no data
([ADR-1180](../../docs/decisions/1180-each-host-contexts-migrations-run-before-the-rollout-and-only-expand-the-schema.md)).
After changing the EF model, delete the context's migration, designer file and model snapshot, and scaffold
`InitialCreate` again (the `Database` project carries the design-time factories, so it is both `--project` and
`--startup-project`):

```pwsh
dotnet tool restore   # first time only (provides dotnet-ef)
dotnet ef migrations add InitialCreate `
  --project hosts/NCode.Identity.OpenId.Host.Database `
  --startup-project hosts/NCode.Identity.OpenId.Host.Database `
  --context OpenIdDbContext `
  --output-dir Migrations/OpenId
```

The Data Protection context scaffolds the same way with `--context DeveloperDataProtectionDbContext` and
`--output-dir Migrations/DeveloperDataProtection`. Strip the UTF-8 BOM the scaffolder writes from each generated file.
`InitialCreateTests` fails a context that holds any migration but `InitialCreate`, and a migration that changes data.
Renaming, retiring or narrowing a setting edits its descriptor and needs no migration: a stored settings document that
names an unregistered setting fails closed
([ADR-1139](../../docs/decisions/1139-setting-names-are-a-closed-vocabulary-changed-outright-and-settings-the-server-cannot-honor-fail-loudly.md)).
A re-scaffold gives `InitialCreate` a fresh identifier. Before it applies anything, the migration worker compares the
migration identifiers each context's history records with the migrations the `Database` project holds, and when the
history records one the project lacks it applies nothing and fails with a message that names the context and says to
reset the local database with `build/dev-db-reset.ps1` (below).

### The expand-only rule governs migrations from the first stable release

From the first stable release ([#535](https://github.com/NCodeGroup/identity/issues/535)), each context's
`InitialCreate` is its baseline and every model change adds a migration, which only expands the schema unless it is
marked a contract step
([ADR-1180](../../docs/decisions/1180-each-host-contexts-migrations-run-before-the-rollout-and-only-expand-the-schema.md)).
The Definition of Done enforces the rule over every migration, the `InitialCreate` migrations included, which pass
unmarked. `ExpandOnlyRuleTests` runs `ExpandOnlyRule.Check` and fails a migration that drops or renames a table or
column; adds a required column without a default; makes a column required, removes the default of a required column,
changes its type, or shortens it or its precision; adds a unique index, unique constraint, primary key, check
constraint or foreign key to an existing table; or adds a foreign key that restricts deleting rows of an existing
table. A migration that runs raw SQL or changes seed data classifies the change with a marker:
`[ExpandMigration("why")]` when the code that reads the existing schema still reads every row it writes, and
`[ContractMigration("why")]` when it does not. A deliberate contract step, such as dropping a column or making one
required, carries `[ContractMigration("why")]`, whose reason says why nothing reads what it removes. A migration that
carries both markers fails.

The Definition of Done fails if the model has changes no migration captures (`dotnet ef migrations
has-pending-model-changes`, run for the cell's two contexts and the directory's), so scaffold the migration before
pushing.

## Purging / resetting the local database

Data is persistent by default. To purge on demand, stop the AppHost and remove the data volume with the helper script —
the next AppHost run rebuilds the schema (migration worker) and re-seeds the dev data:

```pwsh
./build/dev-db-reset.ps1
```

The script auto-detects Docker or Podman and removes the `ncode-identity-openiddb-data` volume (equivalently,
`docker volume rm ncode-identity-openiddb-data`). This is the only reset needed — the provisioned signing keys and the
DataProtection key ring are in the same database and are purged with it.

## Outbound mail

The host mails the one-time codes that verify an email address, reset a forgotten password and complete an email second
factor. The mail goes to the SMTP server that the optional `Mail:Smtp` section names, or through Amazon SES when the
`Mail:AmazonSes` section exists, as set out below
([ADR-1532](../../docs/decisions/1532-outbound-mail-is-a-port-that-composes-each-queued-message-at-delivery-for-a-replaceable-transport-with-smtp-and-amazon-ses-adapters.md)).
Each section is bound strictly and validated when the host starts.

| Setting              | Default       | Meaning                                                                                              |
|----------------------|---------------|------------------------------------------------------------------------------------------------------|
| `Mail:Smtp:Host`     | none          | The SMTP server's host name; required when the section exists                                        |
| `Mail:Smtp:Port`     | `587`         | The server's port, between 1 and 65535                                                               |
| `Mail:Smtp:Tls`      | `StartTls`    | `StartTls` refuses a server that offers no STARTTLS, `ImplicitTls` connects over TLS, `None` is clear |
| `Mail:Smtp:UserName` | none          | The user the connection authenticates as; set with `Password` or not at all                          |
| `Mail:Smtp:Password` | none          | The password the connection authenticates with; set with `UserName` or not at all                    |
| `Mail:Smtp:From`     | none          | The address every message is sent from, which the provider authorizes; required                      |
| `Mail:Smtp:FromName` | none          | The display name of the sender                                                                       |
| `Mail:Smtp:Timeout`  | 30 seconds    | How long a connection or a command waits for the server, between one second and five minutes         |

The host sends through Amazon SES instead when the optional `Mail:AmazonSes` section exists. It is bound strictly and
validated when the host starts, and its credentials come from the default AWS chain, such as a pod's web identity.

| Setting                               | Default    | Meaning                                                                                           |
|---------------------------------------|------------|---------------------------------------------------------------------------------------------------|
| `Mail:AmazonSes:Region`               | none       | The AWS region, such as `us-east-1`, whose Amazon SES endpoint sends the mail; required           |
| `Mail:AmazonSes:From`                 | none       | The address every message is sent from, which a verified Amazon SES identity authorizes; required |
| `Mail:AmazonSes:FromName`             | none       | The display name of the sender                                                                    |
| `Mail:AmazonSes:FromIdentityArn`      | none       | The ARN of the Amazon SES identity that authorizes the sender when it belongs to another account  |
| `Mail:AmazonSes:ConfigurationSetName` | none       | The configuration set every message is sent with, 1 to 64 letters, digits, underscores or hyphens |
| `Mail:AmazonSes:Tags:<name>`          | none       | A tag every message is sent with, at most 50, each name and value 1 to 256 characters             |
| `Mail:AmazonSes:Timeout`              | 30 seconds | How long a call to Amazon SES waits, between one second and five minutes                          |

A host configures one transport: setting both `Mail:Smtp` and `Mail:AmazonSes` fails the host at start. Without either
section the host registers no transport: every delivery fails and is logged, and no mail is sent, so leave the three
settings below off. `Tls=None` sends in clear and exists for the local stack's Mailpit; only a host with
`LocalDevelopment:Enabled` uses it, and the SMTP options validator and the Helm chart refuse it otherwise. The host
queues each mail's model through the job dispatcher and composes the message at each delivery attempt, so the in-process
dispatcher loses the models a stopping replica holds ([#25](https://github.com/NCodeGroup/identity/issues/25)).

A tenant turns the flows on with these tenant settings, each under `OpenId:Platform:Settings`:

| Setting                      | Default    | Merge     | Meaning                                                                              |
|------------------------------|------------|-----------|--------------------------------------------------------------------------------------|
| `password_reset_enabled`     | `false`    | `Replace` | The login page links "Forgot your password?" and a local account resets by email code |
| `email_verification_enabled` | `false`    | `Replace` | The account page links the email page, which verifies the account's address           |
| `email_mfa_required`         | `false`    | `Or`      | A local account's sign-in is completed with an email code; a tenant can't lift a team's |
| `email_code_lifetime`        | 10 minutes | `Min`     | How long a code is accepted, between 1 minute and 1 hour                              |
| `email_code_sends_per_hour`  | `5`        | `Min`     | The most codes one account receives in an hour for one purpose, between 1 and 20      |

See [Email Codes](../../docs/capabilities/email-codes.md). The Helm chart sets the sections through `mail.smtp.*` and
`mail.amazonSes.*`; see the [chart's README](../../charts/ncode-identity-host/README.md#outbound-mail).

## API reference

The host serves its OpenAPI document at `/openapi/v1.json` and its Scalar API reference page at `/scalar/v1`, each
only where the `ApiReference` section enables it. `ApiReference:DocumentEnabled` and `ApiReference:PageEnabled` are
`false` in every environment, and the host's `appsettings.Development.json` sets both to `true`, so a Development run
and the AppHost serve them. Set `ApiReference__DocumentEnabled=true` (and `ApiReference__PageEnabled=true` for the
page) to serve them elsewhere. The page renders the document, so it requires the document: the host refuses to start
with the page alone.

When enabled, both are anonymous. The document lists every management route, schema and scope, while the management
API itself still requires a management access token. The page runs only scripts and styles that carry the response's
nonce, connects only to its own origin, cannot be framed, and turns off Scalar's telemetry, AI agent, MCP integration
and CDN fonts. Its Authorize dialog runs the client-credentials login, pre-filled with the bootstrap administrator only
when `LocalDevelopment:Enabled` is set
([ADR-1481](../../docs/decisions/1481-the-composition-layer-serves-the-api-reference-only-where-a-host-enables-it-and-each-management-problem-says-when-it-occurs.md)).

## Container image

The `Dockerfile` builds the production image from the repository root. Its base images are pinned by tag and digest, and
Dependabot moves the digests
([ADR-1248](../../docs/decisions/1248-the-host-console-and-directory-images-are-chiseled-non-root-multi-arch-digest-pinned-and-log-one-line-json.md));
the Node image's major matches the single pin in `.node-version` at the repository root, which the Definition of Done
checks:

```bash
docker build --file hosts/NCode.Identity.OpenId.Host/Dockerfile --tag ncode-identity-host .
```

The image runs on a chiseled ASP.NET Core base with no shell. It runs as the non-root `app` user (UID 1654), listens on
port **8443** over HTTPS only, and serves the `apps/auth` login bundle from `/app/auth` and the `apps/setup` wizard
bundle from `/app/setup`. It serves the PEM certificate
and private key it finds at `/etc/ncode-identity/tls/tls.crt` and `/etc/ncode-identity/tls/tls.key`
(`Kestrel__Certificates__Default__Path` and `__KeyPath`), so mount them there, as a Kubernetes `kubernetes.io/tls`
Secret does; `Kestrel__Endpoints__<name>__…` settings replace the default endpoint and certificate. TLS ends at the pod:
a proxy in front of it connects over HTTPS. Probe `/health/live` for liveness and `/health/ready` for readiness. The
image writes one JSON object per line to standard output, with a UTC timestamp, so a log collector keeps an entry and
its exception in one record; set `Logging__Console__FormatterName=simple` to write text. The `Container image` check of
the project template builds it for `linux/amd64` and `linux/arm64`, and `Dockerfile.test.ps1` beside the Dockerfile
checks each build's contract
([ADR-1248](../../docs/decisions/1248-the-host-console-and-directory-images-are-chiseled-non-root-multi-arch-digest-pinned-and-log-one-line-json.md)).

The `ProxyClientCertificate` section makes the host require the reverse proxy's client certificate. With
`ProxyClientCertificate__Required=true`, the host answers `403` to every request whose connection carries no certificate
that chains to the authorities in `ProxyClientCertificate__CertificateAuthorityPath` (a PEM file), has the `client auth`
usage, is valid and has a subject listed in `ProxyClientCertificate__AllowedSubjects__0`, `__1` and so on, except
`/health/live` and `/health/ready`, which the kubelet sends without a certificate. It is off by default, and the keys
are refused while `Required` is false. The connection's certificate is the proxy's and is never read as an end client's:
protocol mutual TLS behind the proxy reads `OpenId__MutualTls__CertificateHeaderName`
([ADR-1506](../../docs/decisions/1506-the-ingress-controller-holds-a-client-certificate-the-pods-can-require-and-never-read-as-an-end-clients.md)).

The image never sets `LocalDevelopment:Enabled`, so the host runs the deployment posture, which refuses to start until
the deployment provides:

- A serving certificate: the host serves HTTPS only. It refuses to start when an endpoint is plain HTTP, no endpoint is
  bound, or the certificate it serves has no usable private key, is expired or not yet valid, has an RSA key under 2048
  bits or a signature weaker than SHA-256, or is the ASP.NET Core development certificate
  ([ADR-1504](../../docs/decisions/1504-the-hosts-serve-https-only-and-verify-their-certificate-at-startup.md)).
  A self-signed certificate is accepted; the proxy decides whether to trust it.
- `AllowedHosts`: the public host names. A missing value or `*` is refused.
- `SecretProtection__RootKeyProvider`: a real root key provider (not `ephemeral`) with its settings, such as
  `SecretProtection__RootKeyProviders__Local__KeyPath` for `local`, and either
  `SecretProtection__Recovery__PublicKeyPath` or `SecretProtection__Recovery__Disabled=true`, which acknowledges running
  without a recovery key
  ([ADR-1235](../../docs/decisions/1235-stored-secrets-and-grant-payloads-are-protected-by-a-key-hierarchy-under-an-external-root-key.md)).
- `ConnectionStrings__openiddb`, or the parts `OpenIdDatabase__Host`, `OpenIdDatabase__Port` (optional),
  `OpenIdDatabase__Name`, `OpenIdDatabase__Username` and `OpenIdDatabase__Password`: the Postgres database, as a
  finished Npgsql connection string or as its parts, which the host assembles into one with the password quoted.
  Setting both, or some but not all of the required parts, stops the host at start. The host connects as the runtime
  role, which must not own the tables, be a superuser or have `BYPASSRLS`, or the host refuses to start. It also stores
  the key ring, so the host refuses to start without it
  ([ADR-1509](../../docs/decisions/1509-the-host-chart-passes-a-postgres-operators-secret-as-the-connections-parts-and-the-host-assembles-the-npgsql-connection.md)).
- `OpenId__TenantResolution__StaticSingle__Issuer`: the public issuer URL, or another tenant resolution mode. A served
  tenant without an issuer fails closed
  ([ADR-1165](../../docs/decisions/1165-a-tenants-stored-issuer-is-its-single-origin-and-its-mtls-alias-a-routed-second-host.md)).
- `Cell__Name` and `Cell__Region`: the cell's name, unique across the platform, and the region it runs in, each 1 to 31
  characters of lowercase letters, digits and single hyphens, starting with a letter and ending with a letter or digit,
  with no two hyphens in a row. The name tags the keys the cell creates in a key management service and prefixes its
  Valkey keys. The control-plane cell also sets `Cell__IsControlPlane=true`, and every other cell sets
  `Cell__ControlPlane__Issuer` to the control-plane cell's issuer. A cell on a platform with a directory also sets
  `Cell__ManagementUrl`, whose origin is the origin of its root tenant's issuer, and `Directory__Url`.
  `Cell__KeyCustodyReconcileInterval` (default `00:15:00`, from `00:00:00.001` to `49.17:02:47.294`) sets the time
  between two passes that hold the keys of an incoming tenant that the directory places in the cell
  ([ADR-1411](../../docs/decisions/1411-a-platform-is-a-global-directory-over-independent-cells-and-a-cells-tenants-share-one-database.md)).

More than one replica needs Valkey to share single-use state: set `ConnectionStrings__valkey`, or the parts
`ValkeyConnection__Host`, `ValkeyConnection__Port`, `ValkeyConnection__Username`, `ValkeyConnection__Password` and
`ValkeyConnection__Ssl`. Setting both forms, or the parts without `ValkeyConnection__Host`, stops the host at start
([ADR-1510](../../docs/decisions/1510-the-host-chart-passes-a-valkey-servers-address-and-password-as-parts-and-the-adapter-assembles-the-connection.md)).
Every key and channel the host writes in Valkey starts with `ncode-identity:`, the value of `Cell:Name` and `:`, so cells
can share one Valkey server without sharing state.

The host does not migrate on boot. The image also carries the migration worker, which runs from `/app/migrations` with
`dotnet NCode.Identity.OpenId.Host.MigrationService.dll`. It takes the same database settings with the schema owner's
credentials, and `HostDatabase__RuntimeRole`, the runtime role it grants access to the tables after it migrates.

The Helm chart in [`charts/ncode-identity-host`](../../charts/ncode-identity-host/README.md) deploys the image with
these settings and refuses a release that lacks them.
