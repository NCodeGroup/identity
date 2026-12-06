// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using NCode.Identity.AspNetCore;
using NCode.Identity.Cryptography;
using NCode.Identity.Events.Audit;
using NCode.Identity.OpenId.Authentication.Endpoints.Registration.Grants;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Management.Auditing;
using NCode.Identity.OpenId.Management.Authorization;
using NCode.Identity.OpenId.Management.Contracts;
using NCode.Identity.OpenId.Management.Contracts.Grants;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Registration.AspNetCore;

namespace NCode.Identity.OpenId.Management.Endpoints.Grants;

/*

GET    api/tenants/{tenantId}/grants
GET    api/tenants/{tenantId}/grants/{grantId}
DELETE api/tenants/{tenantId}/grants/{grantId}

POST   api/tenants/{tenantId}/grants/initial-access-tokens

*/

/// <summary>
/// Provides the API endpoints for administering persisted OpenID grants: listing, retrieving, and
/// revoking grants, and minting initial access tokens for protected dynamic client registration. Grants are
/// addressed by their opaque <c>GrantId</c>; the internal <c>HashedKey</c> is never exposed.
/// </summary>
internal class GrantApiEndpointHandler(
    IStoreManagerFactory storeManagerFactory,
    IAuthorizationService authorizationService,
    IManagementAuditRecorder managementAuditRecorder,
    IPersistedGrantService persistedGrantService,
    TimeProvider timeProvider,
    ICryptoService cryptoService
) : BaseApiEndpointHandler, IEndpointProvider
{
    private const long DefaultInitialAccessTokenLifetimeSeconds = 86_400;
    private const long MaxInitialAccessTokenLifetimeSeconds = 2_592_000;

    private IStoreManagerFactory StoreManagerFactory { get; } = storeManagerFactory;
    private IManagementAuditRecorder ManagementAuditRecorder { get; } = managementAuditRecorder;
    private IPersistedGrantService PersistedGrantService { get; } = persistedGrantService;
    private TimeProvider TimeProvider { get; } = timeProvider;

    /// <inheritdoc />
    protected override IAuthorizationService AuthorizationService { get; } = authorizationService;

    /// <inheritdoc />
    protected override ICryptoService CryptoService { get; } = cryptoService;

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        var grants = endpoints.MapGroup("/grants").WithTags(OpenIdConstants.EndpointTags.Grants);

        grants
            .MapGet("", ListGrantsAsync)
            .Produces<CollectionResource<GrantResource>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        grants
            .MapDelete("", RevokeGrantsAsync)
            .Produces<GrantRevocationResult>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        // The response reveals a secret once, so no cache may keep it (ADR-1050).
        grants
            .MapPost("/initial-access-tokens", CreateInitialAccessTokenAsync)
            .Produces<CreatedInitialAccessTokenResource>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .WithNoStore();
        grants
            .MapGet("/{grantId}", GetGrantAsync)
            .Produces<GrantResource>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
        grants
            .MapDelete("/{grantId}", RevokeGrantAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// Maps a <see cref="PersistedGrant"/> to its metadata-only <see cref="GrantResource"/> representation.
    /// </summary>
    /// <param name="grant">The <see cref="PersistedGrant"/> to map.</param>
    /// <returns>The mapped <see cref="GrantResource"/>.</returns>
    internal virtual GrantResource ToGrantResource(PersistedGrant grant)
    {
        return new GrantResource
        {
            GrantId = grant.GrantId,
            GrantType = grant.GrantType,
            TenantId = grant.TenantId,
            ClientId = grant.ClientId,
            SubjectId = grant.SubjectId,
            SessionId = grant.SessionId,
            CreatedWhen = grant.CreatedWhen,
            ExpiresWhen = grant.ExpiresWhen,
            RevokedWhen = grant.RevokedWhen,
            ConsumedWhen = grant.ConsumedWhen,
        };
    }

    /// <summary>
    /// Lists the grants in a tenant.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="tenantId">The identifier of the OpenID Tenant.</param>
    /// <param name="subjectId">When specified, restricts the page to grants for this subject.</param>
    /// <param name="clientId">When specified, restricts the page to grants for this client.</param>
    /// <param name="sessionId">When specified, restricts the page to grants issued under this session.</param>
    /// <param name="grantType">When specified, restricts the page to grants of this type.</param>
    /// <param name="cursor">The opaque continuation token from a previous page, or <c>null</c> for the first page.</param>
    /// <param name="limit">The maximum number of grants to return on the page.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">A page of grants.</response>
    [EndpointName("api/grants/list")]
    internal virtual async ValueTask<IResult> ListGrantsAsync(
        HttpContext httpContext,
        [FromRoute] string tenantId,
        [FromQuery] string? subjectId,
        [FromQuery] string? clientId,
        [FromQuery] string? sessionId,
        [FromQuery] string? grantType,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken
    )
    {
        // A grant list is scoped to the addressed tenant (the query filter enforces it); authorize for that tenant.
        var effectiveLimit = NormalizeLimit(limit);

        var tenantScope = TenantScopeResource.For(tenantId);
        return await ProcessListAsync(
            httpContext,
            tenantScope,
            async () =>
            {
                await using var storeManager = await StoreManagerFactory.CreateAsync(
                    cancellationToken
                );
                var store = storeManager.GetStore<IGrantStore>();
                var grantFilter = new GrantFilter
                {
                    SubjectId = subjectId,
                    ClientId = clientId,
                    SessionId = sessionId,
                    GrantType = grantType,
                };
                var pageRequest = new PageRequest { Cursor = cursor, Limit = effectiveLimit };
                return await store.GetPageAsync(grantFilter, pageRequest, cancellationToken);
            },
            ToGrantResource,
            cancellationToken
        );
    }

    /// <summary>
    /// Bulk-revokes a tenant's grants, filtered by subject, client, and/or session. At least one filter is required.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="tenantId">The identifier of the OpenID Tenant.</param>
    /// <param name="subjectId">When specified, restricts the revocation to grants for this subject.</param>
    /// <param name="clientId">When specified, restricts the revocation to grants for this client.</param>
    /// <param name="sessionId">When specified, restricts the revocation to grants issued under this session.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">The number of grants that were revoked.</response>
    /// <response code="400">Neither a subject, a client, nor a session filter was supplied.</response>
    [EndpointName("api/grants/revoke-many")]
    internal virtual async ValueTask<IResult> RevokeGrantsAsync(
        HttpContext httpContext,
        [FromRoute] string tenantId,
        [FromQuery] string? subjectId,
        [FromQuery] string? clientId,
        [FromQuery] string? sessionId,
        CancellationToken cancellationToken
    )
    {
        // Require at least one filter: an unfiltered bulk revoke would silently revoke the whole tenant.
        var filter = new GrantFilter
        {
            SubjectId = subjectId,
            ClientId = clientId,
            SessionId = sessionId,
        };
        if (filter.IsEmpty)
        {
            return TypedResults.Problem(
                detail: "At least one of 'subjectId', 'clientId', or 'sessionId' must be specified.",
                statusCode: StatusCodes.Status400BadRequest
            );
        }

        var tenantScope = TenantScopeResource.For(tenantId);
        var authorizationResult = await AuthorizationService.AuthorizeAsync(
            httpContext.User,
            tenantScope,
            Operations.Delete
        );

        if (!authorizationResult.Succeeded)
        {
            return AuthorizationFailed(httpContext);
        }

        // A revocation retries a lost race instead of answering 412. See ADR-1222.
        var openIdContext = httpContext.GetOpenIdContext();
        var utcNow = TimeProvider.GetUtcNow();
        var revoked = await PersistedGrantService.RevokeWhereAsync(
            openIdContext,
            filter,
            utcNow,
            cancellationToken
        );

        await ManagementAuditRecorder.RecordGrantsRevokedAsync(
            httpContext,
            tenantId,
            subjectId,
            clientId,
            sessionId,
            revoked
        );

        var revocationResult = new GrantRevocationResult { Revoked = revoked };
        return TypedResults.Json(revocationResult);
    }

    /// <summary>
    /// Mints an initial access token (RFC 7591) that authorizes its bearer to register a new client at the protected
    /// dynamic client registration endpoint. The token is persisted as a hash-keyed <c>initial_access_token</c> grant,
    /// so its plaintext value is revealed exactly once in the response and never retrievable again. The token is
    /// single-use: it registers one client. It expires after one day by default and after at most 30 days.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="tenantId">The identifier of the OpenID Tenant that will own the token.</param>
    /// <param name="request">The token-creation request, carrying an optional description, lifetime, and resource
    /// server the token is scoped to.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="201">The newly minted initial access token, including its one-time plaintext value.</response>
    /// <response code="400">The requested lifetime was not greater than zero or was longer than 30 days, or the
    /// resource server does not exist in the tenant or is a system resource server.</response>
    /// <response code="404">The tenant does not exist.</response>
    [EndpointName("api/grants/initial-access-tokens/create")]
    internal virtual async ValueTask<IResult> CreateInitialAccessTokenAsync(
        HttpContext httpContext,
        [FromRoute] string tenantId,
        [FromBody] CreateInitialAccessTokenRequest request,
        CancellationToken cancellationToken
    )
    {
        var lifetimeSeconds = request.LifetimeSeconds ?? DefaultInitialAccessTokenLifetimeSeconds;
        if (lifetimeSeconds is <= 0 or > MaxInitialAccessTokenLifetimeSeconds)
        {
            return TypedResults.Problem(
                detail: "'lifetimeSeconds' must be greater than zero and at most 2592000 (30 days).",
                statusCode: StatusCodes.Status400BadRequest
            );
        }

        var lifetime = TimeSpan.FromSeconds(lifetimeSeconds);

        var tenantScope = TenantScopeResource.For(tenantId);
        var authorizationResult = await AuthorizationService.AuthorizeAsync(
            httpContext.User,
            tenantScope,
            Operations.Create
        );

        if (!authorizationResult.Succeeded)
        {
            return AuthorizationFailed(httpContext);
        }

        // The caller holds authority at the tenant's node, but the tenant may not exist: the store's insert would fail
        // on it, so the absent tenant is answered 404 before anything else is read or stored.
        var tenantNotFound = await GetTenantNotFoundAsync(tenantId, cancellationToken);
        if (tenantNotFound is not null)
        {
            return tenantNotFound;
        }

        if (request.ResourceServerId is { } resourceServerId)
        {
            var resourceServerError = await AuthorizeResourceServerScopeAsync(
                httpContext,
                tenantId,
                resourceServerId,
                cancellationToken
            );
            if (resourceServerError is not null)
            {
                return resourceServerError;
            }
        }

        var openIdContext = httpContext.GetOpenIdContext();
        var createdWhen = TimeProvider.GetUtcNow();
        var token = CryptoService.GenerateUrlSafeSecret();
        // See ADR-1050.
        httpContext.Response.RegisterForDispose(token);

        var grant = new PersistedGrant<InitialAccessTokenGrant>
        {
            Status = PersistedGrantStatus.Active,
            TenantId = tenantId,
            ClientId = null,
            SubjectId = null,
            SessionId = null,
            Payload = new InitialAccessTokenGrant
            {
                Description = request.Description,
                ResourceServerId = request.ResourceServerId,
            },
        };

        // The grant is keyed by a hash of the token's text, which the persisted-grant service takes as a string.
        var grantKey = token.Reveal().ToString();
        var persistedGrantId = PersistedGrantService.CreateGrantId(
            tenantId,
            OpenIdConstants.PersistedGrantTypes.InitialAccessToken,
            grantKey
        );
        var grantId = await PersistedGrantService.AddAsync(
            openIdContext,
            persistedGrantId,
            grant,
            createdWhen,
            lifetime,
            cancellationToken
        );

        var auditEvent = new InitialAccessTokenCreatedAuditEvent
        {
            EventSource = AuditEventSources.Management,
            TenantId = tenantId,
            ResourceId = grantId,
            ChangeType = ResourceChangeTypes.Created,
            Outcome = AuditOutcome.Success,
        };
        await ManagementAuditRecorder.RecordResourceChangeAsync(httpContext, auditEvent);

        var response = new CreatedInitialAccessTokenResource
        {
            InitialAccessToken = token,
            GrantId = grantId,
            TenantId = tenantId,
            Description = request.Description,
            ResourceServerId = request.ResourceServerId,
            CreatedWhen = createdWhen,
            ExpiresWhen = createdWhen + lifetime,
        };

        return TypedResults.Json(response, statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// Answers <c>404</c> when the tenant does not exist, in a unit of work of its own.
    /// </summary>
    /// <param name="tenantId">The identifier of the tenant.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The not-found result, or <see langword="null"/> when the tenant exists.</returns>
    private async ValueTask<IResult?> GetTenantNotFoundAsync(
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        await using var storeManager = await StoreManagerFactory.CreateAsync(cancellationToken);
        return await GetTenantNotFoundOrDefaultAsync(storeManager, tenantId, cancellationToken);
    }

    // A token scoped to a resource server registers a client that introspects for it and reads every token issued to
    // it, so minting one is a change to the resource server, exactly like binding a client through the management API:
    // the caller must be authorized to update the resource server at the node the request names before it is read,
    // and the resource server must exist in the tenant and must not be a system resource server (ADR-1168, ADR-1192,
    // ADR-1424).
    private async ValueTask<IResult?> AuthorizeResourceServerScopeAsync(
        HttpContext httpContext,
        string tenantId,
        string resourceServerId,
        CancellationToken cancellationToken
    )
    {
        var resourceServerNode = ResourceNode.For(
            tenantId,
            ResourceNodeTypes.ResourceServer,
            resourceServerId
        );
        var authorizationResult = await AuthorizationService.AuthorizeAsync(
            httpContext.User,
            resourceServerNode,
            Operations.Update
        );
        if (!authorizationResult.Succeeded)
        {
            return AuthorizationFailed(httpContext);
        }

        await using var storeManager = await StoreManagerFactory.CreateAsync(cancellationToken);
        var resourceServer = await storeManager
            .GetStore<IResourceServerStore>()
            .GetOrDefaultAsync(resourceServerId, cancellationToken);
        if (
            resourceServer is null
            || !string.Equals(resourceServer.TenantId, tenantId, StringComparison.Ordinal)
        )
        {
            return TypedResults.Problem(
                detail: "The resource server the token is scoped to does not exist in the tenant.",
                statusCode: StatusCodes.Status400BadRequest
            );
        }

        if (resourceServer.IsSystem)
        {
            return TypedResults.Problem(
                detail: "A token cannot be scoped to a system resource server.",
                statusCode: StatusCodes.Status400BadRequest
            );
        }

        return null;
    }

    /// <summary>
    /// Gets a grant.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="tenantId">The identifier of the OpenID Tenant.</param>
    /// <param name="grantId">The opaque identifier of the grant.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">The requested grant.</response>
    /// <response code="404">The grant does not exist.</response>
    [EndpointName("api/grants/get")]
    internal virtual async ValueTask<IResult> GetGrantAsync(
        HttpContext httpContext,
        [FromRoute] string tenantId,
        [FromRoute] string grantId,
        CancellationToken cancellationToken
    )
    {
        // Grants carry an optional tenant, so authorization is evaluated against the addressed tenant scope (the
        // query filter guarantees a returned grant belongs to that tenant) rather than the grant instance.
        var tenantScope = TenantScopeResource.For(tenantId);
        var authorizationResult = await AuthorizationService.AuthorizeAsync(
            httpContext.User,
            tenantScope,
            Operations.Read
        );

        if (!authorizationResult.Succeeded)
        {
            return AuthorizationFailed(httpContext);
        }

        await using var storeManager = await StoreManagerFactory.CreateAsync(cancellationToken);
        var store = storeManager.GetStore<IGrantStore>();

        var grant = await store.GetOrDefaultAsync(grantId, cancellationToken);
        if (grant is null)
        {
            return ManagementProblems.ResourceNotFound();
        }

        var grantResource = ToGrantResource(grant);
        return TypedResults.Json(grantResource);
    }

    /// <summary>
    /// Revokes a grant.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="tenantId">The identifier of the OpenID Tenant.</param>
    /// <param name="grantId">The opaque identifier of the grant.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="204">The grant was revoked.</response>
    /// <response code="404">The grant does not exist.</response>
    [EndpointName("api/grants/revoke")]
    internal virtual async ValueTask<IResult> RevokeGrantAsync(
        HttpContext httpContext,
        [FromRoute] string tenantId,
        [FromRoute] string grantId,
        CancellationToken cancellationToken
    )
    {
        var tenantScope = TenantScopeResource.For(tenantId);
        var authorizationResult = await AuthorizationService.AuthorizeAsync(
            httpContext.User,
            tenantScope,
            Operations.Delete
        );

        if (!authorizationResult.Succeeded)
        {
            return AuthorizationFailed(httpContext);
        }

        await using var storeManager = await StoreManagerFactory.CreateAsync(cancellationToken);
        var store = storeManager.GetStore<IGrantStore>();

        var grant = await store.GetOrDefaultAsync(grantId, cancellationToken);
        if (grant is null)
        {
            return ManagementProblems.ResourceNotFound();
        }

        // Soft-revoke is idempotent: an already-revoked grant is left untouched. A revocation retries a lost race
        // instead of answering 412. See ADR-1222.
        if (grant.RevokedWhen is null)
        {
            var openIdContext = httpContext.GetOpenIdContext();
            var revokeFilter = new GrantFilter { GrantId = grant.GrantId };
            var utcNow = TimeProvider.GetUtcNow();
            var revoked = await PersistedGrantService.RevokeWhereAsync(
                openIdContext,
                revokeFilter,
                utcNow,
                cancellationToken
            );

            if (revoked > 0)
            {
                await ManagementAuditRecorder.RecordGrantRevokedAsync(
                    httpContext,
                    tenantId,
                    grant.SubjectId,
                    grant.ClientId,
                    grant.GrantType
                );
            }
        }

        return TypedResults.NoContent();
    }
}
