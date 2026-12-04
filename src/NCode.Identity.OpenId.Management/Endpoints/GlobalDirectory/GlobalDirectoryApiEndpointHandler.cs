// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using NCode.Identity.Cryptography;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Management.Contracts;
using NCode.Identity.OpenId.Management.Contracts.GlobalDirectory;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Registration.AspNetCore;

namespace NCode.Identity.OpenId.Management.Endpoints.GlobalDirectory;

/*

GET api/directory/tenant-move-offers (control-plane cell only)
GET api/directory/retired-tenant-ids (control-plane cell only)
GET api/directory/retired-team-ids (control-plane cell only)

*/

/// <summary>
/// Provides the API endpoints that list what only the global directory knows: the unexpired tenant move offers, the
/// retired tenant identifiers with the issuers each gave up, and the retired team identifiers. The directory owns these
/// records, so the routes are mapped only on the control-plane cell. Every list is authorized at the platform node and
/// answers one page at a time.
/// </summary>
// See ADR-1537.
internal class GlobalDirectoryApiEndpointHandler(
    ITenantDirectory tenantDirectory,
    ITeamDirectory teamDirectory,
    IPageCursorProtector pageCursorProtector,
    IAuthorizationService authorizationService,
    ICryptoService cryptoService,
    IOptions<CellOptions> cellOptions
) : BaseApiEndpointHandler, IEndpointProvider
{
    /// <summary>
    /// Gets the <see cref="ITenantDirectory"/> that lists the tenant move offers and the retired tenant identifiers.
    /// </summary>
    private ITenantDirectory TenantDirectory { get; } = tenantDirectory;

    /// <summary>
    /// Gets the <see cref="ITeamDirectory"/> that lists the retired team identifiers.
    /// </summary>
    private ITeamDirectory TeamDirectory { get; } = teamDirectory;

    /// <summary>
    /// Gets the <see cref="IPageCursorProtector"/> that seals the cursor each page hands out and opens the one a caller
    /// returns.
    /// </summary>
    private IPageCursorProtector PageCursorProtector { get; } = pageCursorProtector;

    /// <summary>
    /// Gets the <see cref="CellOptions"/> that say whether this cell is the control plane.
    /// </summary>
    private CellOptions CellOptions { get; } = cellOptions.Value;

    /// <inheritdoc />
    protected override IAuthorizationService AuthorizationService { get; } = authorizationService;

    /// <inheritdoc />
    protected override ICryptoService CryptoService { get; } = cryptoService;

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        // The directory's anchor-only listings are served by the control-plane cell, so no other cell maps the routes.
        if (!CellOptions.IsControlPlane)
        {
            return;
        }

        endpoints
            .MapGet("/directory/tenant-move-offers", ListTenantMoveOffersAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<CollectionResource<TenantMoveOfferResource>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        endpoints
            .MapGet("/directory/retired-tenant-ids", ListRetiredTenantIdsAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<CollectionResource<RetiredTenantIdResource>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        endpoints
            .MapGet("/directory/retired-team-ids", ListRetiredTeamIdsAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<CollectionResource<RetiredTeamIdResource>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>
    /// Maps a <see cref="TenantMoveOffer"/> to its <see cref="TenantMoveOfferResource"/> representation.
    /// </summary>
    /// <param name="offer">The <see cref="TenantMoveOffer"/> to map.</param>
    /// <returns>The mapped <see cref="TenantMoveOfferResource"/>.</returns>
    internal virtual TenantMoveOfferResource ToTenantMoveOfferResource(TenantMoveOffer offer) =>
        new()
        {
            TenantId = offer.TenantId,
            FromCell = offer.FromCell,
            ToCell = offer.ToCell,
            CreatedWhen = offer.CreatedWhen,
            ExpiresWhen = offer.ExpiresWhen,
        };

    /// <summary>
    /// Maps a <see cref="RetiredTenantId"/> to its <see cref="RetiredTenantIdResource"/> representation.
    /// </summary>
    /// <param name="id">The <see cref="RetiredTenantId"/> to map.</param>
    /// <returns>The mapped <see cref="RetiredTenantIdResource"/>.</returns>
    internal virtual RetiredTenantIdResource ToRetiredTenantIdResource(RetiredTenantId id)
    {
        var retiredIssuers = new List<string>(id.RetiredIssuers.Count);
        foreach (var retiredIssuer in id.RetiredIssuers)
        {
            retiredIssuers.Add(retiredIssuer);
        }

        return new RetiredTenantIdResource
        {
            TenantId = id.TenantId,
            RetiredWhen = id.RetiredWhen,
            RetiredIssuers = retiredIssuers,
        };
    }

    /// <summary>
    /// Maps a <see cref="RetiredTeamId"/> to its <see cref="RetiredTeamIdResource"/> representation.
    /// </summary>
    /// <param name="id">The <see cref="RetiredTeamId"/> to map.</param>
    /// <returns>The mapped <see cref="RetiredTeamIdResource"/>.</returns>
    internal virtual RetiredTeamIdResource ToRetiredTeamIdResource(RetiredTeamId id) =>
        new() { TeamId = id.TeamId, RetiredWhen = id.RetiredWhen };

    /// <summary>
    /// Lists the unexpired tenant move offers that the global directory holds. A page can hold fewer offers than the
    /// limit, or none, and still carry a continuation token, so a caller follows the token until the page carries none.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="cursor">The opaque continuation token from a previous page, or <c>null</c> for the first
    /// page.</param>
    /// <param name="limit">The maximum number of offers to return on the page.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">A page of the unexpired tenant move offers.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/directory/tenant-move-offers/list")]
    internal virtual ValueTask<IResult> ListTenantMoveOffersAsync(
        HttpContext httpContext,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken
    ) =>
        ListDirectoryPageAsync(
            httpContext,
            "directory/tenant-move-offers",
            cursor,
            limit,
            TenantDirectory.ListMoveOffersAsync,
            ToTenantMoveOfferResource,
            cancellationToken
        );

    /// <summary>
    /// Lists the retired tenant identifiers that the global directory holds, with the issuers each gave up.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="cursor">The opaque continuation token from a previous page, or <c>null</c> for the first
    /// page.</param>
    /// <param name="limit">The maximum number of identifiers to return on the page.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">A page of the retired tenant identifiers.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/directory/retired-tenant-ids/list")]
    internal virtual ValueTask<IResult> ListRetiredTenantIdsAsync(
        HttpContext httpContext,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken
    ) =>
        ListDirectoryPageAsync(
            httpContext,
            "directory/retired-tenant-ids",
            cursor,
            limit,
            TenantDirectory.ListRetiredTenantIdsAsync,
            ToRetiredTenantIdResource,
            cancellationToken
        );

    /// <summary>
    /// Lists the retired team identifiers that the global directory holds.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="cursor">The opaque continuation token from a previous page, or <c>null</c> for the first
    /// page.</param>
    /// <param name="limit">The maximum number of identifiers to return on the page.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">A page of the retired team identifiers.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/directory/retired-team-ids/list")]
    internal virtual ValueTask<IResult> ListRetiredTeamIdsAsync(
        HttpContext httpContext,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken
    ) =>
        ListDirectoryPageAsync(
            httpContext,
            "directory/retired-team-ids",
            cursor,
            limit,
            TeamDirectory.ListRetiredTeamIdsAsync,
            ToRetiredTeamIdResource,
            cancellationToken
        );

    /// <summary>
    /// Lists one page of a global directory collection: authorizes the caller at the platform node, reads the
    /// continuation from the cursor, fetches the page from the directory, maps it, and binds the directory's next
    /// continuation into an opaque cursor for the collection.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="collection">The name of the collection that the cursor pages. The cursor is bound to it.</param>
    /// <param name="cursor">The opaque continuation token from a previous page, or <c>null</c> for the first
    /// page.</param>
    /// <param name="limit">The maximum number of items to return on the page.</param>
    /// <param name="listAsync">A function that lists a page from the global directory.</param>
    /// <param name="mapper">A function that maps a directory item to its response representation.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <typeparam name="TItem">The type of the directory item.</typeparam>
    /// <typeparam name="TResource">The type of the response representation.</typeparam>
    /// <returns>An <see cref="IResult"/> representing the outcome of the request.</returns>
    private async ValueTask<IResult> ListDirectoryPageAsync<TItem, TResource>(
        HttpContext httpContext,
        string collection,
        string? cursor,
        int? limit,
        Func<string?, int, CancellationToken, ValueTask<DirectoryPage<TItem>>> listAsync,
        Func<TItem, TResource> mapper,
        CancellationToken cancellationToken
    )
    {
        var effectiveLimit = NormalizeLimit(limit);
        var platformNode = GetPlatformNode(httpContext);

        async ValueTask<PagedResult<TItem>> FetchAsync()
        {
            var continuation = DirectoryPageCursor.UnprotectOrDefault(
                PageCursorProtector,
                collection,
                cursor
            );
            var page = await listAsync(continuation, effectiveLimit, cancellationToken);

            string? nextCursor = null;
            if (page.Continuation is not null)
                nextCursor = DirectoryPageCursor.Protect(
                    PageCursorProtector,
                    collection,
                    page.Continuation
                );

            return new PagedResult<TItem> { Items = page.Items, NextCursor = nextCursor };
        }

        try
        {
            return await ProcessListAsync(
                httpContext,
                platformNode,
                FetchAsync,
                mapper,
                cancellationToken
            );
        }
        catch (DirectoryUnavailableException)
        {
            return DirectoryUnavailableProblem.Create(httpContext);
        }
    }
}
