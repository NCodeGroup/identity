/**
 * TypeScript mirrors of the Management REST contracts
 * (NCode.Identity.OpenId.Management.Abstractions / Contracts). These are hand-modeled from the
 * server resources; keep them in sync with the C# contracts.
 */

/** Mirror of `CollectionResource<T>`. */
export type CollectionResource<T> = {
  readonly items: readonly T[];
  readonly continuationToken?: string;
};

/**
 * Mirror of an RFC 9457 problem details response and the extension members that `ManagementProblemMembers` names.
 * `retryAfterSeconds` is the whole number of seconds to wait, the same value as the `Retry-After` header, `placedCell`
 * is the cell the global directory already places a tenant in, which the `409` of a tenant export carries, and
 * `moveOutcome` is `unknown` when a tenant import cannot tell whether the global directory moved the tenant.
 */
export type ManagementProblem = {
  readonly type?: string;
  readonly title?: string;
  readonly status?: number;
  readonly detail?: string;
  readonly retryAfterSeconds?: number;
  readonly placedCell?: string;
  readonly moveOutcome?: string;
};

/** Mirror of `TenantResource`. */
export type TenantResource = {
  readonly tenantId: string;
  /** The team the tenant belongs to; it never changes. */
  readonly teamId: string;
  readonly concurrencyToken: string;
  readonly issuer: string | null;
  /** The https origin of the tenant's RFC 8705 mutual-TLS endpoint aliases, or `null` when it has none. */
  readonly mtlsEndpointAliasAuthority: string | null;
  readonly isDisabled: boolean;
  readonly displayName: string;
  /**
   * The tenant's effective environment, or absent when it cannot be determined (its settings need repair, or name a
   * type that is not registered).
   */
  readonly environment?: TenantEnvironmentResource;
};

/**
 * Mirror of `TenantEnvironmentResource`: a tenant's effective `environment_type` and `environment_name`. The
 * vocabulary of types is open, so tell production from every other environment by `isProduction`, not by the name.
 */
export type TenantEnvironmentResource = {
  readonly type: string;
  readonly name: string | null;
  readonly isProduction: boolean;
};

/**
 * Mirror of `CreateTenantRequest`. The tenant id is chosen by its creator and cannot change: 1 to 63 lowercase letters,
 * digits, or hyphens that start and end with a letter or digit. `settings` is the initial JSON settings object (empty
 * by default; settings have their own PATCH endpoint). A `null` issuer or mTLS endpoint alias takes the one the
 * server's tenant strategy derives for the tenant.
 */
export type CreateTenantRequest = {
  readonly tenantId: string;
  readonly issuer: string | null;
  readonly mtlsEndpointAliasAuthority: string | null;
  readonly displayName: string;
  readonly isDisabled: boolean;
  readonly settings: Readonly<Record<string, unknown>>;
};

/**
 * The mutable tenant metadata a JSON Patch may modify (mirror of `UpdateTenantRequest`). The store
 * turns this into a `replace`-only JSON Patch document; keys match the server's wire property names.
 * A `null` issuer or mTLS endpoint alias restores the one the server's tenant strategy derives for the
 * tenant.
 */
export type UpdateTenantFields = {
  readonly issuer: string | null;
  readonly mtlsEndpointAliasAuthority: string | null;
  readonly displayName: string;
  readonly isDisabled: boolean;
};

/** Mirror of `TenantAddressFailure`: one reason a tenant cannot be served at a proposed address. */
export type TenantAddressFailure = {
  readonly detail: string;
  /** A conflict with another tenant (the write would answer `409`) rather than an invalid value (`400`). */
  readonly isConflict: boolean;
};

/**
 * Mirror of `TenantAddressResource`: the preview of a tenant's address (its id, issuer, and mTLS
 * endpoint alias) before it is created or either changes, judged by the same rules as the write itself.
 */
export type TenantAddressResource = {
  readonly tenantId: string;
  /** The proposed issuer, else the tenant's current one, else the one its strategy derives; or `null`. */
  readonly issuer: string | null;
  /** Whether {@link TenantAddressResource.issuer} is the one the tenant strategy derives. */
  readonly isIssuerDerived: boolean;
  /** The proposed mTLS endpoint alias, else the tenant's current one, else the one its strategy derives; or `null`. */
  readonly mtlsEndpointAliasAuthority: string | null;
  /** Whether {@link TenantAddressResource.mtlsEndpointAliasAuthority} is the one the tenant strategy derives. */
  readonly isMtlsEndpointAliasAuthorityDerived: boolean;
  /** Whether a tenant with the id already exists, so a new tenant cannot take it. */
  readonly exists: boolean;
  readonly failures: readonly TenantAddressFailure[];
};

/**
 * Mirror of `TenantPromotionEnvironmentSettings`: the environment-bound setting values for a resource a promotion
 * writes, addressed by its id in the target tenant.
 */
export type TenantPromotionEnvironmentSettings = {
  readonly resourceType: string;
  readonly resourceId: string;
  readonly settings: Readonly<Record<string, unknown>>;
};

/** Mirror of `TenantConfigurationScope`: a scope of an exported resource server. */
export type TenantConfigurationScope = {
  readonly value: string;
  readonly description?: string | null;
  readonly isSystem: boolean;
};

/** Mirror of `TenantConfigurationResourceServer`: a resource server of an exported tenant, with its scopes. */
export type TenantConfigurationResourceServer = {
  readonly resourceServerId: string;
  readonly identifier: string;
  readonly name: string;
  readonly isSystem: boolean;
  readonly isDisabled: boolean;
  readonly settings: Readonly<Record<string, unknown>>;
  readonly scopes: readonly TenantConfigurationScope[];
};

/** Mirror of `TenantConfigurationClient`: a client of an exported tenant; it carries no secrets. */
export type TenantConfigurationClient = {
  readonly clientId: string;
  readonly isDisabled: boolean;
  readonly resourceServerId?: string | null;
  readonly settings: Readonly<Record<string, unknown>>;
};

/** Mirror of `TenantConfigurationClientGrant`: the scopes a client may request from a resource server. */
export type TenantConfigurationClientGrant = {
  readonly clientId: string;
  readonly resourceServerId: string;
  readonly scopes: readonly string[];
};

/**
 * Mirror of `TenantConfigurationDocument`: the configuration of one tenant (settings, clients, client grants and
 * resource servers, never secrets), stamped with the region of the cell that exported it.
 */
export type TenantConfigurationDocument = {
  readonly sourceTenantId: string;
  readonly region: string;
  readonly settings: Readonly<Record<string, unknown>>;
  readonly clients: readonly TenantConfigurationClient[];
  readonly clientGrants: readonly TenantConfigurationClientGrant[];
  readonly resourceServers: readonly TenantConfigurationResourceServer[];
};

/**
 * Mirror of `PromoteTenantRequest`: the configuration promoted into the tenant whose route carries the request. The
 * source is either `sourceTenantId`, a tenant of the same cell, or `source`, a configuration exported from another cell
 * of the region; a request names one of them. `environmentSettings` supplies values that belong to the target's
 * environment.
 */
export type PromoteTenantRequest = {
  readonly sourceTenantId?: string;
  readonly source?: TenantConfigurationDocument;
  readonly environmentSettings: readonly TenantPromotionEnvironmentSettings[];
};

/**
 * Mirror of `TenantPromotionChangeResource`: one resource a promotion creates, updates or leaves unchanged. `action`
 * is one of `created`, `updated` or `unchanged`.
 */
export type TenantPromotionChange = {
  readonly resourceType: string;
  readonly resourceId: string;
  readonly action: string;
};

/**
 * Mirror of `TenantPromotionNoteResource`: something to know about a promoted resource, such as a credential the
 * target must be given (`credential_required`), an environment-bound setting left unset
 * (`environment_setting_unset`) or a host-managed client the promotion leaves alone (`host_managed`).
 */
export type TenantPromotionNote = {
  readonly resourceType: string;
  readonly resourceId: string;
  readonly code: string;
  readonly detail: string;
  readonly settingName?: string | null;
};

/** Mirror of `TenantPromotionErrorResource`: a reason the promotion cannot be applied. */
export type TenantPromotionError = {
  readonly resourceType: string;
  readonly detail: string;
  readonly resourceId?: string | null;
};

/**
 * Mirror of `TenantPromotionResource`: the report of a promotion preview (`isApplied` is `false`) or of an applied
 * promotion (`isApplied` is `true`).
 */
export type TenantPromotionResource = {
  readonly teamId: string;
  readonly sourceTenantId: string;
  readonly targetTenantId: string;
  readonly isApplied: boolean;
  readonly changes: readonly TenantPromotionChange[];
  readonly notes: readonly TenantPromotionNote[];
  readonly errors: readonly TenantPromotionError[];
};

/** Mirror of `TeamResource`: a team groups tenants under one administrative boundary. */
export type TeamResource = {
  readonly teamId: string;
  readonly concurrencyToken: string;
  readonly displayName: string;
  readonly isDisabled: boolean;
  /** The team directly above, or null for a top-level team; it never changes. */
  readonly parentTeamId?: string | null;
};

/**
 * Mirror of `CellResource`: one cell of the platform, with the region it serves and whether it is the control plane.
 */
export type CellResource = {
  readonly name: string;
  readonly region: string;
  /** The cell's kind, such as `shared`, `dedicated` or `sovereign`. */
  readonly kind: string;
  readonly isControlPlane: boolean;
  /** Whether the cell has a registration in the global directory. */
  readonly isRegistered: boolean;
  /** Whether the cell is retired; a retired name is never reissued. */
  readonly isRetired: boolean;
  /**
   * The cell's position on the change feed; absent for the control-plane cell, which writes the feed, and in a list of
   * cells.
   */
  readonly feed?: CellFeedResource;
};

/**
 * Mirror of `CellFeedResource`, a cell's position on the global directory's change feed: the sequence the cell sent in
 * its last read, the time of that read, both null before its first read, and the feed's newest sequence.
 */
export type CellFeedResource = {
  readonly sequence: number | null;
  readonly readWhen: string | null;
  readonly latestSequence: number;
};

/**
 * Mirror of `CellTenantResource`, a tenant the global directory reserves for or places in a cell. `state` is `reserved`
 * or `placed`; `retiredIssuers` are the issuers it gave up by a change of issuer.
 */
export type CellTenantResource = {
  readonly tenantId: string;
  readonly issuer: string | null;
  readonly teamId: string | null;
  readonly state: string;
  readonly retiredIssuers: readonly string[];
};

/**
 * Mirror of `TenantMoveOfferResource`, an unexpired offer the global directory holds to move a tenant from one cell to
 * another.
 */
export type TenantMoveOfferResource = {
  readonly tenantId: string;
  readonly fromCell: string;
  readonly toCell: string;
  readonly createdWhen: string;
  readonly expiresWhen: string;
};

/**
 * Mirror of `RetiredTenantIdResource`, a tenant identifier the global directory retired and never reissues;
 * `retiredIssuers` are every issuer the tenant gave up, by a change of issuer or by its retirement.
 */
export type RetiredTenantIdResource = {
  readonly tenantId: string;
  readonly retiredWhen: string;
  readonly retiredIssuers: readonly string[];
};

/** Mirror of `RetiredTeamIdResource`, a team identifier the global directory retired and never reissues. */
export type RetiredTeamIdResource = {
  readonly teamId: string;
  readonly retiredWhen: string;
};

/** Mirror of `CellScopeResource`: the cell that answers, as its own console sees it. */
export type CellScopeResource = {
  readonly name: string;
  readonly region: string;
  /** The cell's kind, such as `shared`, `dedicated` or `sovereign`. */
  readonly kind: string;
  /** Whether the cell has a management tenant of its own. */
  readonly hasManagementTenant: boolean;
};

/** Mirror of `RegisterCellRequest`: the region, kind and JSON Web Key Set that register a cell with the directory. */
export type RegisterCellRequest = {
  readonly region: string;
  readonly kind: string;
  /** The cell's public JSON Web Key Set. */
  readonly jwks: Readonly<Record<string, unknown>>;
};

/** Mirror of `RoleAssignmentResource`: one role a principal holds at one node of the resource tree. */
export type RoleAssignmentResource = {
  readonly assignmentId: string;
  readonly principalId: string;
  readonly roleName: string;
  readonly resourceType: string;
  readonly resourceId: string;
  readonly tenantId: string;
};

/** Mirror of `PrincipalSummaryResource`: who a principal is, for a person to recognise it. */
export type PrincipalSummaryResource = {
  readonly principalId: string;
  readonly principalType: string;
  readonly displayName: string;
  readonly userName: string | null;
};

/** Mirror of `RoleHolderResource`: a principal that holds one role at a node. */
export type RoleHolderResource = {
  readonly assignmentId: string;
  readonly principalId: string;
  readonly roleName: string;
  /** The control plane's summary of the principal, or `null` only when the assignment's principal no longer exists. */
  readonly principal: PrincipalSummaryResource | null;
};

/**
 * Mirror of `RoleListResource`: the principals that hold one role at a node and whether the caller may grant and revoke
 * it there (ADR-1465).
 */
export type RoleListResource = {
  readonly items: readonly RoleHolderResource[];
  readonly canChange: boolean;
};

/**
 * Mirror of `AddRoleHolderRequest`: the body that grants the role of a role list at its node to a principal, named by
 * its identifier or by its username.
 */
export type AddRoleHolderRequest =
  | { readonly principalId: string; readonly userName?: never }
  | { readonly userName: string; readonly principalId?: never };

/**
 * Mirror of `CallerResource`: where the signed-in caller holds authority (ADR-1465). `principalId` is
 * `null` when the caller resolves to no principal.
 */
export type CallerResource = {
  readonly principalId: string | null;
  readonly isPlatformAdministrator: boolean;
  readonly assignments: readonly RoleAssignmentResource[];
  /** The roles the caller holds at the answering cell's node, such as `CellAdmin`. */
  readonly cellRoles: readonly string[];
};

/**
 * Mirror of `CreateTeamRequest`. The team id is chosen by its creator and cannot change. `settings` is
 * the initial JSON settings object (empty by default; settings have their own PATCH endpoint).
 */
export type CreateTeamRequest = {
  readonly teamId: string;
  readonly displayName: string;
  readonly isDisabled: boolean;
  readonly settings: Readonly<Record<string, unknown>>;
};

/**
 * The mutable team metadata a JSON Patch may modify (mirror of `UpdateTeamRequest`). The store
 * turns this into a `replace`-only JSON Patch document; keys match the server's wire property names.
 */
export type UpdateTeamFields = {
  readonly displayName: string;
  readonly isDisabled: boolean;
};

/**
 * Mirror of `ClientResource`. A client has no display name; it is identified by id.
 * `resourceServerId` names the resource server the client acts for — its credential at the token
 * introspection endpoint, accepted nowhere else — or is `null` for an ordinary client.
 */
export type ClientResource = {
  readonly clientId: string;
  readonly tenantId: string;
  readonly concurrencyToken: string;
  readonly isDisabled: boolean;
  readonly resourceServerId: string | null;
  /** The client's principal, which role assignments name to grant the client authority. */
  readonly principalId: string;
  /**
   * The type of the node that owns this machine client — `platform` or `team` — or `null` for an ordinary client
   * (ADR-1466).
   */
  readonly owningNodeType: string | null;
  /**
   * The identifier of the node that owns this machine client: the team's id, or `platform`; `null` for an ordinary
   * client.
   */
  readonly owningNodeId: string | null;
};

/**
 * Mirror of `CreateClientRequest`. The client id is generated by the server. Only a cell's platform machine client sets
 * `clientId`, as `cell-` followed by the cell name; every other request leaves it unset. `jwks` is the client's public
 * JSON Web Key Set (for `private_key_jwt`), and `settings` is the initial JSON settings object (empty by default;
 * settings have their own PATCH endpoint). `resourceServerId` binds the new client to the resource server it acts for;
 * the binding cannot change after the client is created.
 */
export type CreateClientRequest = {
  readonly clientId?: string;
  readonly isDisabled: boolean;
  readonly resourceServerId?: string | null;
  readonly jwks?: unknown;
  readonly settings: Readonly<Record<string, unknown>>;
};

/**
 * The mutable client metadata a JSON Patch may modify (mirror of `UpdateClientRequest`). The store
 * turns this into a `replace`-only JSON Patch document; keys match the server's wire property names.
 */
export type UpdateClientFields = {
  readonly isDisabled: boolean;
};

/**
 * Mirror of `LocalAccountResource`. `connectionId` names the local connection the account belongs to. `principalId` is
 * the account's principal, which role assignments name, or `null` when it has none. `userName` is `null` for an account
 * that signs in by email alone.
 */
export type LocalAccountResource = {
  readonly tenantId: string;
  readonly connectionId: string;
  readonly localAccountId: string;
  readonly principalId: string | null;
  readonly userName: string | null;
  readonly displayName: string;
  readonly email: string | null;
  readonly emailVerified: boolean;
  readonly isEnabled: boolean;
  readonly concurrencyToken: string;
};

/** Mirror of `CreateLocalAccountRequest`. */
export type CreateLocalAccountRequest = {
  readonly userName: string | null;
  readonly displayName?: string;
  readonly password: string;
  readonly email?: string;
  readonly emailVerified?: boolean;
  readonly isEnabled?: boolean;
};

/**
 * The mutable local-account fields a JSON Patch may modify. The store turns this into a `replace`-only JSON Patch
 * document; keys match the server's wire property names.
 */
export type UpdateLocalAccountFields = {
  readonly displayName: string;
  readonly userName: string | null;
  readonly email: string | null;
  readonly emailVerified: boolean;
};

/** Mirror of `LocalAccountClaim` — one profile claim of a local account. */
export type LocalAccountClaim = {
  readonly type: string;
  readonly value: string;
};

/** Mirror of `LocalAccountClaimsResource` — a local account's full set of profile claims. */
export type LocalAccountClaimsResource = {
  readonly tenantId: string;
  readonly localAccountId: string;
  readonly claims: readonly LocalAccountClaim[];
  readonly concurrencyToken: string;
};

/**
 * Mirror of `LocalAccountMetadataResource` — a local account's server-owned metadata bags, which live on its owning
 * principal. `profileMetadata` is owner-updatable and `systemMetadata` is server-controlled; both are free-form JSON
 * objects. The `concurrencyToken` is the owning principal's.
 */
export type LocalAccountMetadataResource = {
  readonly tenantId: string;
  readonly localAccountId: string;
  readonly principalId: string;
  readonly profileMetadata: unknown;
  readonly systemMetadata: unknown;
  readonly concurrencyToken: string;
};

/** Mirror of `SetLocalAccountClaimsRequest` — the replacement profile claims. */
export type SetLocalAccountClaimsRequest = {
  readonly claims: readonly LocalAccountClaim[];
};

/**
 * Mirror of `SetLocalAccountMetadataRequest`. A bag left out keeps its current value; one given replaces it as a
 * free-form JSON object.
 */
export type SetLocalAccountMetadataRequest = {
  readonly profileMetadata?: Readonly<Record<string, unknown>>;
  readonly systemMetadata?: Readonly<Record<string, unknown>>;
};

/** Mirror of `ResetLocalAccountPasswordRequest`. */
export type ResetLocalAccountPasswordRequest = {
  readonly password: string;
};

/**
 * Mirror of `ConnectionResource`: a tenant-scoped, named sign-in resource of a registered strategy. `name` and
 * `strategy` are immutable; `isSystem` marks a reserved connection that cannot be deleted; `options` is the strategy's
 * JSON object (a `local` connection names its account store as `{ "store": "<name>" }`).
 */
export type ConnectionResource = {
  readonly tenantId: string;
  readonly connectionId: string;
  readonly concurrencyToken: string;
  readonly name: string;
  readonly displayName: string;
  readonly strategy: string;
  readonly isSystem: boolean;
  readonly isEnabled: boolean;
  readonly options: Readonly<Record<string, unknown>>;
};

/**
 * Mirror of `CreateConnectionRequest`. The connection id is server-generated; `name` is the operator-chosen, immutable
 * name. `options` and `settings` default to empty objects when omitted.
 */
export type CreateConnectionRequest = {
  readonly name: string;
  readonly displayName: string;
  readonly strategy: string;
  readonly isEnabled?: boolean;
  readonly options?: Readonly<Record<string, unknown>>;
  readonly settings?: Readonly<Record<string, unknown>>;
};

/**
 * The mutable connection fields a JSON Patch may modify (`name` and `strategy` are immutable; settings have their own
 * surface). The store turns this into a `replace`-only JSON Patch document; keys match the server's wire property
 * names.
 */
export type UpdateConnectionFields = {
  readonly displayName: string;
  readonly isEnabled: boolean;
  readonly options: Readonly<Record<string, unknown>>;
};

/** Mirror of `ConnectionSettingsResource`: the `connection`-scope settings document of one connection. */
export type ConnectionSettingsResource = {
  readonly tenantId: string;
  readonly connectionId: string;
  readonly concurrencyToken: string;
  readonly settings: Readonly<Record<string, unknown>>;
};

/** Mirror of `ScopeResource` — a scope (a permission, in Auth0 terms) owned by a resource server. */
export type ScopeResource = {
  readonly value: string;
  readonly description: string | null;
  readonly isSystem: boolean;
};

/**
 * Mirror of `ResourceServerResource` (an API, in Auth0 terms; tenant scope). The server embeds the
 * owned {@link ScopeResource} list inline, so browsing resource servers already yields their scopes.
 * `isSystem` marks a reserved, system-owned resource server that cannot be deleted. The opaque
 * JSON `settings` object is managed through its own surface and is not modeled here.
 */
export type ResourceServerResource = {
  readonly tenantId: string;
  readonly resourceServerId: string;
  readonly identifier: string;
  readonly concurrencyToken: string;
  readonly name: string;
  readonly isSystem: boolean;
  readonly isDisabled: boolean;
  readonly scopes: readonly ScopeResource[];
};

/**
 * Mirror of `CreateResourceServerRequest`. The resource-server id is server-generated (not supplied);
 * `identifier` is the operator-chosen audience and is immutable after creation. `settings` is the
 * initial JSON settings object (empty by default; settings have their own surface).
 */
export type CreateResourceServerRequest = {
  readonly identifier: string;
  readonly name: string;
  readonly isDisabled: boolean;
  readonly settings: Readonly<Record<string, unknown>>;
};

/**
 * The mutable resource-server metadata a JSON Patch may modify (subset of `UpdateResourceServerRequest`;
 * `identifier` is immutable and `settings` is managed separately). The store turns this into a
 * `replace`-only JSON Patch document; keys match the server's wire property names.
 */
export type UpdateResourceServerFields = {
  readonly name: string;
  readonly isDisabled: boolean;
};

/**
 * Mirror of `CreateScopeRequest`. The scope `value` is the operator-chosen permission string and is
 * immutable after creation (it is the resource identifier on the wire).
 */
export type CreateScopeRequest = {
  readonly value: string;
  readonly description: string | null;
};

/**
 * Mirror of `UpdateScopeRequest`. The server binds scope updates as a whole-resource `PUT` (not a
 * JSON Patch), and the scope value is immutable, so only the description is sent.
 */
export type UpdateScopeRequest = {
  readonly description: string | null;
};

/**
 * Mirror of `GrantResource` (tenant scope) — a metadata-only projection of a persisted grant. Sensitive
 * grant material (hashed keys, payload contents) is never exposed. Grants are read-only administratively:
 * the only mutation is revocation (a delete). `revokedWhen`/`consumedWhen`/`expiresWhen` are `null` until
 * the grant reaches that state. Timestamps are ISO-8601 strings on the wire.
 */
export type GrantResource = {
  readonly grantId: string;
  readonly grantType: string;
  readonly tenantId: string;
  readonly clientId: string | null;
  readonly subjectId: string | null;
  readonly createdWhen: string;
  readonly expiresWhen: string | null;
  readonly revokedWhen: string | null;
  readonly consumedWhen: string | null;
};

/** Mirror of `GrantRevocationResult` — the count returned by a bulk (filtered) grant revocation. */
export type GrantRevocationResult = {
  readonly revoked: number;
};

/**
 * Mirror of `SecretResource` — metadata-only projection of a persisted secret. The key material is never
 * returned by a read path; only {@link CreatedSecretResource} carries it, once, at creation (ADR-1050).
 * Timestamps are ISO-8601 strings on the wire.
 */
export type SecretResource = {
  readonly secretId: string;
  /** The key identifier (`kid`) the key is selected by: the one it was imported with, or `secretId` when none. */
  readonly keyId: string;
  readonly concurrencyToken: string;
  readonly use: string | null;
  readonly algorithm: string | null;
  readonly createdWhen: string;
  // See ADR-1403.
  /** When the secret starts to sign or encrypt; a key published ahead of its use carries a future instant. */
  readonly activatesWhen: string;
  /** When the secret stops signing or encrypting while it still verifies or decrypts until `expiresWhen`. */
  readonly retiresWhen: string;
  readonly expiresWhen: string;
  readonly secretType: string;
  readonly keySizeBits: number;
  // See ADR-1404.
  /**
   * The component that manages the secret's lifecycle on its own, such as `tenant_key_rollover` for a key the server
   * provisioned, or `null` when the secret keeps the lifecycle its creator gave it.
   */
  readonly managedBy: string | null;
  // See ADR-1391.
  /**
   * Whether the server holds only a one-way verifier of the shared secret: it authenticates a method that compares the
   * secret, never one that uses it as a key, such as `client_secret_jwt` or an `HS256` request object.
   */
  readonly isVerifier: boolean;
  // See ADR-1476.
  /**
   * The remote key provider whose key management service holds the key's private half, such as `aws-kms`, or `null`
   * for a key the server holds.
   */
  readonly remoteKeyProvider: string | null;
};

/**
 * Mirror of a `*SecretsResource` wrapper (e.g. `ClientSecretsResource`). The owner embeds its secret list
 * inline along with the owner-level concurrency token.
 */
export type SecretsResource = {
  readonly concurrencyToken: string;
  readonly secrets: readonly SecretResource[];
};

/**
 * Mirror of `CreateSecretRequest`. The key material is generated server-side; the caller never supplies it.
 * `secretType` is one of the secret types the capabilities list (e.g. `symmetric`, `rsa`, `ecc`, `okp`); `curve` is the
 * JWK `crv` name for a secret type with curves and `null` for one without; `expiresWhen` is an ISO-8601 string.
 */
export type CreateSecretRequest = {
  readonly secretType: string;
  readonly keySizeBits: number;
  readonly curve?: string | null;
  readonly use: string | null;
  readonly algorithm: string | null;
  readonly expiresWhen: string;
};

/**
 * Mirror of `RotateSecretRequest`. The server adds a replacement of the rotated client secret's type, use, and
 * algorithm and keeps the rotated secret, so both authenticate while its holder switches. `expiresWhen` is the
 * replacement's ISO-8601 expiry and `rotatedExpiresWhen` the rotated secret's, never later than its current one.
 * See ADR-1320.
 */
export type RotateSecretRequest = {
  readonly expiresWhen: string;
  readonly rotatedExpiresWhen?: string;
};

/**
 * Mirror of `CreateRemoteSecretRequest`. `POST /api/tenants/{tenantId}/secrets/remote` creates the key in the
 * provider's key management service (KMS), which keeps its private half, and reveals nothing.
 */
// See ADR-1476 and ADR-1471.
export type CreateRemoteSecretRequest = {
  readonly remoteKeyProvider: string;
  readonly secretType: string;
  readonly keySizeBits: number;
  readonly curve?: string | null;
  readonly algorithm: string;
  readonly expiresWhen: string;
  readonly activatesWhen?: string;
  readonly retiresWhen?: string;
};

/**
 * Mirror of `ImportRemoteSecretRequest`. `POST /api/tenants/{tenantId}/secrets/remote/import` reads the key's public
 * half from the KMS, checks it is a key of the named type, size and curve, stores it once the key signs a challenge
 * that half verifies, or decrypts a challenge encrypted to that half, and never destroys a bound key.
 */
// See ADR-1476 and ADR-1471.
export type ImportRemoteSecretRequest = {
  readonly remoteKeyProvider: string;
  readonly remoteKeyId: string;
  readonly secretType: string;
  readonly keySizeBits: number;
  readonly curve?: string | null;
  readonly algorithm: string;
  readonly expiresWhen: string;
  readonly activatesWhen?: string;
  readonly retiresWhen?: string;
};

/**
 * Mirror of `CreatedSecretResource` — the create response. It carries the same metadata as
 * {@link SecretResource} plus `secretMaterial`: the one-time, base64url-encoded key material revealed only
 * here and never again (`null` for asymmetric secrets, which have no externally-held material). See ADR-1050.
 */
export type CreatedSecretResource = SecretResource & {
  readonly secretMaterial: string | null;
};

/**
 * Mirror of `PublicKeyResource` — the public key material of an asymmetric secret, in two representations:
 * `jwk` (an RFC 7517 JSON Web Key carrying only the public members, the same shape the JWKS endpoint publishes)
 * and `pem` (a `SubjectPublicKeyInfo` PEM string). No private material is ever included; only asymmetric secrets
 * (`rsa`, `ecc`) expose this sub-resource. See ADR-1268.
 */
export type PublicKeyResource = {
  readonly secretId: string;
  readonly secretType: string;
  readonly jwk: Readonly<Record<string, unknown>>;
  readonly pem: string;
};

/**
 * Mirror of `SecretTypeCapabilityResource` — one secret type the server understands and the capabilities it
 * exposes. Drives capability-based UI (for example which types expose an exportable public key) from server
 * discovery rather than hard-coded assumptions.
 */
export type SecretTypeCapability = {
  readonly secretType: string;
  readonly isAsymmetric: boolean;
  readonly supportsPublicKeyExport: boolean;
};

/** Mirror of `EccCurveCapabilityResource` — an elliptic curve the server supports for generating ECC secrets. */
export type EccCurveCapability = {
  readonly curveName: string;
  readonly curveSizeBits: number;
};

/** Mirror of `KeyBitSizesResource` — an inclusive range of legal key sizes (bits). `skipBits` 0 means fixed size. */
export type KeyBitSizes = {
  readonly minBits: number;
  readonly maxBits: number;
  readonly skipBits: number;
};

/**
 * Mirror of `AlgorithmCurveCapabilityResource` — one curve an algorithm accepts keys of a secret type on, with the size
 * of its keys.
 */
export type AlgorithmCurveCapability = {
  /** The JWK `crv` name of the curve (e.g. `P-384`, `secp256k1`, `X25519`). */
  readonly curveName: string;
  readonly curveSizeBits: number;
};

/**
 * Mirror of `AlgorithmKeyTypeCapabilityResource` — one secret type an algorithm accepts, with the key sizes and curves
 * legal for keys of that type. An algorithm such as `ECDH-ES` lists one per secret type it serves
 * ({@link https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md | NCodeGroup/Jose ADR-1389}).
 */
export type AlgorithmKeyTypeCapability = {
  /** The secret-type discriminator (e.g. `rsa`, `ecc`, `okp`) whose key material is compatible with the algorithm. */
  readonly secretType: string;
  readonly keyBitSizes: readonly KeyBitSizes[];
  /**
   * The curves keys of the secret type must be on for the algorithm, in its order of preference (e.g. `secp256k1`
   * for `ES256K`), each with its key size; empty when the type has no curve.
   */
  readonly curves: readonly AlgorithmCurveCapability[];
};

/**
 * Mirror of `AlgorithmCapabilityResource` — one signature or key-management algorithm the server supports, with
 * its implied use and each compatible secret type with its legal key sizes and curves, so the create-secret form can
 * drive its algorithm, use, key-size and curve inputs from server discovery rather than hard-coded defaults.
 */
export type AlgorithmCapability = {
  readonly code: string;
  /** The key use the algorithm implies: `sig` for signature, `enc` for key-management. */
  readonly use: string;
  /** The compatible secret types, each with its legal key sizes and curves, in the algorithm's order of preference. */
  readonly keyTypes: readonly AlgorithmKeyTypeCapability[];
};

/**
 * Mirror of `RemoteKeyAlgorithmCapabilityResource` — one signature or key-management algorithm a remote key provider
 * holds keys for, with the use and the type, size and curve of the key.
 */
export type RemoteKeyAlgorithmCapability = {
  readonly algorithm: string;
  /** The key use the algorithm implies: `sig` for signature, `enc` for key-management. */
  readonly use: string;
  readonly secretType: string;
  readonly keySizeBits: number;
  readonly curve?: string | null;
};

/**
 * Mirror of `RemoteKeyProviderCapabilityResource` — a remote key provider the deployment describes, with the signature
 * and key-management algorithms it holds keys for.
 */
export type RemoteKeyProviderCapability = {
  readonly name: string;
  /** Whether the provider creates keys; the console offers creation only in one that does. */
  readonly createsKeys: boolean;
  readonly algorithms: readonly RemoteKeyAlgorithmCapability[];
};

/**
 * Mirror of `ManagementCapabilitiesResource` — the server-wide management capabilities discovery document
 * returned by `GET /api/capabilities`. Intentionally extensible with additional capability sections over time.
 */
export type ManagementCapabilitiesResource = {
  readonly secretTypes: readonly SecretTypeCapability[];
  readonly eccCurves?: readonly EccCurveCapability[];
  readonly algorithms?: readonly AlgorithmCapability[];
  readonly remoteKeyProviders?: readonly RemoteKeyProviderCapability[];
};

/**
 * Mirror of a `*SettingsResource` wrapper (e.g. `ClientSettingsResource`). `settings` is the opaque persisted
 * JSON settings object (a map of setting name to value); the owner-level `concurrencyToken` guards edits.
 */
export type SettingsResource = {
  readonly concurrencyToken: string;
  readonly settings: Readonly<Record<string, unknown>>;
};

/**
 * Mirror of a `*EffectiveSettingsResource` wrapper. `settings` is the read-only merged (platform and team baseline +
 * persisted overrides + descriptor defaults) flat JSON object the authorization server resolves at runtime.
 */
export type EffectiveSettingsResource = {
  readonly settings: Readonly<Record<string, unknown>>;
};

/**
 * Mirror of `SettingLimitsResource`: the limits an owner's settings may carry and whether the caller may change them
 * (ADR-1418).
 */
export type SettingLimitsResource = {
  readonly names: readonly string[];
  readonly canChange: boolean;
};

/**
 * Mirror of `TenantUsageEntry` — one row of the durable usage ledger (ADR-1199): a tenant's `count` of a `meter` (an
 * open vocabulary, e.g. `requests` or `token_requests`) on a UTC calendar `day` (`YYYY-MM-DD` on the wire).
 */
export type TenantUsageEntry = {
  readonly day: string;
  readonly meter: string;
  readonly count: number;
};

/**
 * Mirror of `TenantUsageResource` — a tenant's usage ledger for the inclusive range of UTC days `from`..`to`
 * (`YYYY-MM-DD`), ordered by day then meter. The server defaults the range to the last 30 days and caps it at 366.
 */
export type TenantUsageResource = {
  readonly tenantId: string;
  readonly from: string;
  readonly to: string;
  readonly entries: readonly TenantUsageEntry[];
};

/**
 * Mirror of `TeamUsageEntry` — one row of a team's usage ledger: a tenant's `count` of a `meter` (an open
 * vocabulary, e.g. `requests` or `token_requests`) on a UTC calendar `day` (`YYYY-MM-DD` on the wire).
 */
export type TeamUsageEntry = {
  readonly teamId: string;
  readonly tenantId: string;
  readonly day: string;
  readonly meter: string;
  readonly count: number;
};

/**
 * Mirror of `TeamUsageResource` — the usage of a team's tenants for the inclusive range of UTC days `from`..`to`
 * (`YYYY-MM-DD`), ordered by day then meter. The server defaults the range to the last 30 days and caps it at 366.
 */
export type TeamUsageResource = {
  readonly teamId: string;
  readonly from: string;
  readonly to: string;
  readonly entries: readonly TeamUsageEntry[];
};

/**
 * Mirror of `CreateInitialAccessTokenRequest` (RFC 7591). Mints a token that authorizes its bearer to register a new
 * client at the protected dynamic client registration endpoint. `description` is an optional administrative note;
 * `lifetimeSeconds` is an optional lifetime (`null` means a one-day lifetime; at most 30 days). `resourceServerId`
 * scopes the token to a resource server, so the client it registers is bound to it and introspects for it (ADR-1192).
 */
export type CreateInitialAccessTokenRequest = {
  readonly description: string | null;
  readonly lifetimeSeconds: number | null;
  readonly resourceServerId?: string | null;
};

/**
 * Mirror of `CreatedInitialAccessTokenResource` — the mint response. The `initialAccessToken` plaintext is revealed
 * exactly once here and never again (the grant store persists only its salted hash, like ADR-1050 secret material).
 * `grantId` addresses the backing grant for later revocation; `expiresWhen` is when the single-use token expires.
 * `resourceServerId` is the resource server the token is scoped to, if any. Timestamps are ISO-8601 strings on the
 * wire.
 */
export type CreatedInitialAccessTokenResource = {
  readonly initialAccessToken: string;
  readonly grantId: string;
  readonly tenantId: string;
  readonly description: string | null;
  readonly resourceServerId?: string | null;
  readonly createdWhen: string;
  readonly expiresWhen: string | null;
};

// See ADR-1407.
/**
 * Mirror of `EncryptionKeyResource` — one master key of a tenant or of the platform. It carries no key material,
 * wrapped key or key check.
 */
export type EncryptionKeyResource = {
  readonly keyId: string;
  /** The version of the key within its owner, starting at one. */
  readonly version: number;
  /** `active` for the key that protects new values, `retired` for an older one; an unknown state counts as retired. */
  readonly state: string;
  readonly createdWhen: string;
  readonly retiredWhen: string | null;
  /** The name of the root key provider that wraps the key. */
  readonly rootKeyProvider: string;
  readonly rootKeyId: string;
  /** The identifier of the recovery key that also wraps the key, or `null` when no recovery copy exists. */
  readonly recoveryKeyId: string | null;
  /**
   * The reference of the tenant's own root key that wraps the key (ADR-1414), or `null` when the deployment's root key
   * wraps it.
   */
  readonly rootKeyReference: string | null;
  /**
   * The identity the server reaches the tenant's own root key through (ADR-1414), or `null` when it reaches the key
   * through the deployment's own identity or the deployment's root key wraps the key.
   */
  readonly rootKeyAccessIdentity: string | null;
};

// See ADR-1414.
/**
 * Mirror of `EncryptionRootKeyResource` — the root key a tenant brings: the key wrapper that reaches it, the reference
 * that names it and its last validation. It carries no key material.
 */
export type EncryptionRootKeyResource = {
  /** The name of the key wrapper that reaches the key, such as `aws-kms`. */
  readonly provider: string;
  /** The reference that names the key at its provider, such as a KMS key ARN. */
  readonly keyReference: string;
  /**
   * The identity the server reaches the key through, such as an IAM role ARN, a service account email or a Microsoft
   * Entra tenant ID, or `null` when it reaches the key through the deployment's own identity.
   */
  readonly accessIdentity: string | null;
  /** `active`, `unavailable` or `removing`; an unknown state counts as unavailable. */
  readonly state: string;
  readonly createdWhen: string;
  readonly stateChangedWhen: string;
  /** When the last validation succeeded, or `null` when none has. */
  readonly validatedWhen: string | null;
  /** When the last validation failed, or `null` when none has. */
  readonly failedWhen: string | null;
  /** Why the last validation failed, or `null` when it did not. */
  readonly failure: string | null;
};

/** Mirror of `EncryptionKeysResource` — the master keys of an owner, newest version first. */
export type EncryptionKeysResource = {
  readonly keys: readonly EncryptionKeyResource[];
  /** Whether new keys are also wrapped under a recovery key. */
  readonly recoveryConfigured: boolean;
  /** The root key the tenant brings, or `null` when the deployment's root key wraps its keys. */
  readonly rootKey: EncryptionRootKeyResource | null;
  /** The key wrapper names a tenant may choose a root key from; empty on the platform. */
  readonly rootKeyProviders: readonly string[];
  /**
   * The value an identity the tenant grants can require of the server, such as the external ID of an AWS role's trust
   * policy; `null` when the owner cannot bring a key.
   */
  readonly rootKeyAccessBinding: string | null;
};

/**
 * Mirror of `TeamRootKeyResource` — the root key a team brings for one region: the key wrapper that reaches it, the
 * reference that names it and the identity the server reaches it through. It carries no key material.
 */
export type TeamRootKeyResource = {
  readonly region: string;
  /** The name of the key wrapper that reaches the key, such as `aws-kms`. */
  readonly provider: string;
  /** The reference that names the key at its provider, such as a KMS key ARN. */
  readonly keyReference: string;
  /** The identity the server reaches the key through, or absent when it uses the deployment's own identity. */
  readonly accessIdentity?: string | null;
};

/** Mirror of `TeamRootKeysResource` — the root keys of a team per region, with what the team may choose from. */
export type TeamRootKeysResource = {
  readonly rootKeys: readonly TeamRootKeyResource[];
  /** The key wrapper names the team may choose a root key from. */
  readonly rootKeyProviders: readonly string[];
  /**
   * The value an identity the team grants can require of the server, such as the external ID of an AWS role's trust
   * policy.
   */
  readonly rootKeyAccessBinding: string;
};

/** Mirror of `EncryptionKeyRotationResource` — the result of a rekey. */
export type EncryptionKeyRotationResource = {
  readonly activeKey: EncryptionKeyResource;
  /** The key the rekey retired, or `null` when the owner had no active key. */
  readonly retiredKey: EncryptionKeyResource | null;
};

/** Mirror of `EncryptionRootKeyRequest` — the root key a tenant sets. */
export type EncryptionRootKeyRequest = {
  readonly provider: string;
  readonly keyReference: string;
  /**
   * The identity the server takes on to reach the key, such as an IAM role ARN, a service account email or a Microsoft
   * Entra tenant ID; omitted, the deployment's own identity reaches it.
   */
  readonly accessIdentity?: string | null;
};

/** Mirror of `EncryptionRootKeyChangeResource` — the result of setting a root key. */
export type EncryptionRootKeyChangeResource = {
  readonly rootKey: EncryptionRootKeyResource;
  /** The key the root key change created, or `null` when it created none. */
  readonly activeKey: EncryptionKeyResource | null;
  /** The key the root key change retired, or `null` when it retired none. */
  readonly retiredKey: EncryptionKeyResource | null;
  /** How many master keys were rewrapped under the root key. */
  readonly rewrappedKeys: number;
  /** How many master keys could not be rewrapped yet. */
  readonly failedKeys: number;
};

/**
 * Mirror of `TenantTransferKeyResource` — the one-time transfer key a cell issues to receive a tenant: its `kid` and
 * the public key as a JSON Web Key (`jwk`) for the `ECDH-ES+A256KW` algorithm.
 */
export type TenantTransferKeyResource = {
  readonly kid: string;
  readonly jwk: Readonly<Record<string, unknown>>;
};

/**
 * Mirror of `TenantExportRequest` — the request to export a disabled tenant: the public half (`jwk`) of the receiving
 * cell's transfer key, to which the export is sealed, and the name of the cell the tenant is offered to (`targetCell`),
 * which the package names, so only that cell imports it.
 */
export type TenantExportRequest = {
  readonly jwk: Readonly<Record<string, unknown>>;
  /**
   * The name of the cell that receives the tenant; the exporting cell offers the tenant to it in the global directory.
   */
  readonly targetCell: string;
};

/**
 * Mirror of `TenantExportResource` — the export of a disabled tenant as a compact JWE (`package`) to the receiving
 * cell's transfer key.
 */
export type TenantExportResource = {
  readonly package: string;
};

/**
 * Mirror of `TenantImportRequest` — the request to import a tenant: the `kid` of the transfer key the receiving cell
 * issued and the sealed export (`package`) sealed to it.
 */
export type TenantImportRequest = {
  readonly kid: string;
  readonly package: string;
};

/** Mirror of `TenantImportResource` — the tenant a cell imported and the cell it came from. */
export type TenantImportResource = {
  readonly tenantId: string;
  readonly sourceCell: string;
};
