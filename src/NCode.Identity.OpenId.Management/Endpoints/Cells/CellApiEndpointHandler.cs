// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using NCode.Identity.Cryptography;
using NCode.Identity.Events.Audit;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Management.Auditing;
using NCode.Identity.OpenId.Management.Contracts;
using NCode.Identity.OpenId.Management.Contracts.Cells;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Registration.AspNetCore;
using NCode.Identity.Secrets.Persistence;

namespace NCode.Identity.OpenId.Management.Endpoints.Cells;

/*

GET    api/cells (control-plane cell only)
GET    api/cells/{name}
GET    api/cells/{name}/tenants
PUT    api/cells/{name}
DELETE api/cells/{name}

*/

/// <summary>
/// Provides the API endpoints that list, read, register and retire the cells of the platform, and list the tenants that
/// the global directory reserves for or places in a cell. Reading a cell also reports how far it has read the global
/// directory's change feed, unless it is the control-plane cell. The directory owns the registry, so the routes are
/// mapped only on the control-plane cell. The list answers any caller that the management caller gate authenticated
/// from a management access token, which it reads from <see cref="IManagementCallerFeature"/>; reading, registering and
/// retiring a cell, and listing its tenants, are authorized at the platform node. No route returns a cell's management
/// URL.
/// </summary>
internal class CellApiEndpointHandler(
    ICellDirectory cellDirectory,
    ITenantDirectory tenantDirectory,
    IPageCursorProtector pageCursorProtector,
    IAuthorizationService authorizationService,
    ICryptoService cryptoService,
    IPublicJwksReader publicJwksReader,
    IManagementAuditRecorder managementAuditRecorder,
    IOptions<CellOptions> cellOptions
) : BaseApiEndpointHandler, IEndpointProvider
{
    private ICellDirectory CellDirectory { get; } = cellDirectory;
    private ITenantDirectory TenantDirectory { get; } = tenantDirectory;
    private IPageCursorProtector PageCursorProtector { get; } = pageCursorProtector;
    private IPublicJwksReader PublicJwksReader { get; } = publicJwksReader;
    private IManagementAuditRecorder ManagementAuditRecorder { get; } = managementAuditRecorder;
    private CellOptions CellOptions { get; } = cellOptions.Value;

    /// <inheritdoc />
    protected override IAuthorizationService AuthorizationService { get; } = authorizationService;

    /// <inheritdoc />
    protected override ICryptoService CryptoService { get; } = cryptoService;

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        // The directory's cell list is served by the control-plane cell, so no other cell maps the route.
        if (!CellOptions.IsControlPlane)
        {
            return;
        }

        endpoints
            .MapGet("/cells", ListCellsAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<IReadOnlyList<CellResource>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        endpoints
            .MapGet("/cells/{name}", GetCellAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<CellResource>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        endpoints
            .MapPut("/cells/{name}", RegisterCellAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<CellResource>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        endpoints
            .MapDelete("/cells/{name}", RetireCellAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        endpoints
            .MapGet("/cells/{name}/tenants", ListCellTenantsAsync)
            .WithTags(OpenIdConstants.EndpointTags.Platform)
            .AddEndpointFilter<ControlPlaneScopeEndpointFilter>()
            .Produces<CollectionResource<CellTenantResource>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>
    /// Maps a <see cref="CellDescriptor"/> to its <see cref="CellResource"/> representation, which leaves out the
    /// cell's management URL.
    /// </summary>
    /// <param name="descriptor">The <see cref="CellDescriptor"/> to map.</param>
    /// <param name="feedPosition">The cell's <see cref="CellFeedPosition"/> on the global directory's change feed, or
    /// <c>null</c> when the response carries none.</param>
    /// <returns>The mapped <see cref="CellResource"/>.</returns>
    internal virtual CellResource ToCellResource(
        CellDescriptor descriptor,
        CellFeedPosition? feedPosition
    )
    {
        var feed = feedPosition is null ? null : ToCellFeedResource(feedPosition);
        return new CellResource
        {
            Name = descriptor.Name,
            Region = descriptor.Region,
            Kind = descriptor.Kind,
            IsControlPlane = descriptor.IsControlPlane,
            IsRegistered = descriptor.IsRegistered,
            IsRetired = descriptor.IsRetired,
            Feed = feed,
        };
    }

    /// <summary>
    /// Maps a <see cref="CellFeedPosition"/> to its <see cref="CellFeedResource"/> representation.
    /// </summary>
    /// <param name="position">The <see cref="CellFeedPosition"/> to map.</param>
    /// <returns>The mapped <see cref="CellFeedResource"/>.</returns>
    internal virtual CellFeedResource ToCellFeedResource(CellFeedPosition position) =>
        new()
        {
            Sequence = position.Sequence,
            ReadWhen = position.ReadWhen,
            LatestSequence = position.LatestSequence,
        };

    /// <summary>
    /// Lists the cells of the platform.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">The cells of the platform.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/cells/list")]
    internal virtual async ValueTask<IResult> ListCellsAsync(
        HttpContext httpContext,
        CancellationToken cancellationToken
    )
    {
        if (httpContext.Features.Get<IManagementCallerFeature>() is null)
            return ManagementProblems.AuthenticationRequired(httpContext);

        try
        {
            var descriptors = await CellDirectory.ListAsync(cancellationToken);
            var cells = descriptors.Select(descriptor => ToCellResource(descriptor, null)).ToList();
            return TypedResults.Json(cells);
        }
        catch (DirectoryUnavailableException)
        {
            return DirectoryUnavailableProblem.Create(httpContext);
        }
    }

    /// <summary>
    /// Gets a cell of the platform, whether it is retired or not, with its position on the global directory's change
    /// feed unless it is the control-plane cell.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="name">The name of the cell.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">The cell, with its position on the global directory's change feed unless it is the
    /// control-plane cell.</response>
    /// <response code="404">No cell has the name.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    // See ADR-1537.
    [EndpointName("api/cells/get")]
    internal virtual async ValueTask<IResult> GetCellAsync(
        HttpContext httpContext,
        [FromRoute] string name,
        CancellationToken cancellationToken
    )
    {
        var platformNode = GetPlatformNode(httpContext);
        var authorizationFailure = await GetAuthorizationFailureAsync(
            httpContext,
            platformNode,
            Operations.Read,
            cancellationToken
        );
        if (authorizationFailure is not null)
            return authorizationFailure;

        try
        {
            var descriptor = await CellDirectory.GetOrDefaultAsync(name, cancellationToken);
            if (descriptor is null)
                return ManagementProblems.ResourceNotFound();

            CellFeedPosition? feedPosition = null;

            // The control-plane cell writes the change feed and reads none, so it has no position on it.
            if (!descriptor.IsControlPlane)
                feedPosition = await CellDirectory.GetFeedPositionOrDefaultAsync(
                    name,
                    cancellationToken
                );

            var resource = ToCellResource(descriptor, feedPosition);
            return TypedResults.Json(resource);
        }
        catch (DirectoryUnavailableException)
        {
            return DirectoryUnavailableProblem.Create(httpContext);
        }
    }

    /// <summary>
    /// Maps a <see cref="CellTenant"/> to its <see cref="CellTenantResource"/> representation.
    /// </summary>
    /// <param name="tenant">The <see cref="CellTenant"/> to map.</param>
    /// <returns>The mapped <see cref="CellTenantResource"/>.</returns>
    internal virtual CellTenantResource ToCellTenantResource(CellTenant tenant) =>
        new()
        {
            TenantId = tenant.TenantId,
            Issuer = tenant.Issuer,
            TeamId = tenant.TeamId,
            State = tenant.State,
            RetiredIssuers = [.. tenant.RetiredIssuers],
        };

    /// <summary>
    /// Lists the tenants that the global directory reserves for or places in a cell, whether or not the cell answers.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="name">The name of the cell.</param>
    /// <param name="cursor">The opaque continuation token from a previous page, or <c>null</c> for the first
    /// page.</param>
    /// <param name="limit">The maximum number of tenants to return on the page.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">A page of the tenants that the directory reserves for or places in the cell.</response>
    /// <response code="404">The global directory holds no record of the cell.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/cells/tenants/list")]
    internal virtual async ValueTask<IResult> ListCellTenantsAsync(
        HttpContext httpContext,
        [FromRoute] string name,
        [FromQuery] string? cursor,
        [FromQuery] int? limit,
        CancellationToken cancellationToken
    )
    {
        var effectiveLimit = NormalizeLimit(limit);
        var collection = $"directory/cells/{name}/tenants";
        var platformNode = GetPlatformNode(httpContext);

        async ValueTask<PagedResult<CellTenant>?> FetchAsync()
        {
            var continuation = DirectoryPageCursor.UnprotectOrDefault(
                PageCursorProtector,
                collection,
                cursor
            );
            var page = await TenantDirectory.ListCellTenantsOrDefaultAsync(
                name,
                continuation,
                effectiveLimit,
                cancellationToken
            );
            if (page is null)
                return null;

            string? nextCursor = null;
            if (page.Continuation is not null)
                nextCursor = DirectoryPageCursor.Protect(
                    PageCursorProtector,
                    collection,
                    page.Continuation
                );

            return new PagedResult<CellTenant> { Items = page.Items, NextCursor = nextCursor };
        }

        try
        {
            return await ProcessListOrNotFoundAsync(
                httpContext,
                platformNode,
                FetchAsync,
                ToCellTenantResource,
                cancellationToken
            );
        }
        catch (DirectoryUnavailableException)
        {
            return DirectoryUnavailableProblem.Create(httpContext);
        }
    }

    /// <summary>
    /// Registers a cell with the global directory, so the cell can authenticate to the directory's token endpoint with
    /// the keys of the request's JSON Web Key Set.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="name">The name of the cell.</param>
    /// <param name="request">The region, kind and public JSON Web Key Set of the cell.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="200">The registered cell.</response>
    /// <response code="400">The region or kind is blank, or the key set is not a valid public JSON Web Key Set.</response>
    /// <response code="409">The directory refuses the registration; the detail names the reason.</response>
    /// <response code="415">The request body is not JSON.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/cells/register")]
    internal virtual async ValueTask<IResult> RegisterCellAsync(
        HttpContext httpContext,
        [FromRoute] string name,
        [FromBody] RegisterCellRequest request,
        CancellationToken cancellationToken
    )
    {
        var platformNode = GetPlatformNode(httpContext);
        var authorizationFailure = await GetAuthorizationFailureAsync(
            httpContext,
            platformNode,
            Operations.Update,
            cancellationToken
        );
        if (authorizationFailure is not null)
            return authorizationFailure;

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.Region))
            errors["region"] = ["The region is required."];

        if (string.IsNullOrWhiteSpace(request.Kind))
            errors["kind"] = ["The kind is required."];
        else if (!CellKindRules.IsValidKind(request.Kind))
            errors["kind"] = [$"The kind must be {CellKindRules.Description}."];

        if (!PublicJwksReader.TryRead(request.Jwks, out _, out var jwksError))
            errors["jwks"] = [jwksError];

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        var registration = new CellRegistration
        {
            Name = name,
            Region = request.Region,
            Kind = request.Kind,
            Jwks = request.Jwks,
        };

        try
        {
            await CellDirectory.RegisterAsync(registration, cancellationToken);

            // A registration the directory accepts stores exactly these values: it refuses the control-plane cell,
            // a retired cell and another region or kind.
            var resource = new CellResource
            {
                Name = name,
                Region = request.Region,
                Kind = request.Kind,
                IsControlPlane = false,
                IsRegistered = true,
                IsRetired = false,
            };
            var resourceValues = ToResourceValues(resource);
            await ManagementAuditRecorder.RecordPlatformChangedAsync(
                httpContext,
                ResourceChangeTypes.Updated,
                resourceValues
            );

            return TypedResults.Json(resource);
        }
        catch (CellDirectoryConflictException exception)
        {
            return ConflictProblem(exception);
        }
        catch (DirectoryUnavailableException)
        {
            return DirectoryUnavailableProblem.Create(httpContext);
        }
    }

    /// <summary>
    /// Retires a cell, so its name is never reissued.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <param name="name">The name of the cell.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <response code="204">The cell is retired.</response>
    /// <response code="409">The cell still holds tenants or is the control-plane cell; the detail names the reason.</response>
    /// <response code="503">The global directory cannot be reached; the response carries Retry-After.</response>
    [EndpointName("api/cells/retire")]
    internal virtual async ValueTask<IResult> RetireCellAsync(
        HttpContext httpContext,
        [FromRoute] string name,
        CancellationToken cancellationToken
    )
    {
        var platformNode = GetPlatformNode(httpContext);
        var authorizationFailure = await GetAuthorizationFailureAsync(
            httpContext,
            platformNode,
            Operations.Delete,
            cancellationToken
        );
        if (authorizationFailure is not null)
            return authorizationFailure;

        try
        {
            await CellDirectory.RetireAsync(name, cancellationToken);
            var retired = new { name };
            var resourceValues = ToResourceValues(retired);
            await ManagementAuditRecorder.RecordPlatformChangedAsync(
                httpContext,
                ResourceChangeTypes.Deleted,
                resourceValues
            );

            return TypedResults.NoContent();
        }
        catch (CellDirectoryConflictException exception)
        {
            return ConflictProblem(exception);
        }
        catch (DirectoryUnavailableException)
        {
            return DirectoryUnavailableProblem.Create(httpContext);
        }
    }

    /// <summary>
    /// Answers <c>409 Conflict</c> with the directory's detail.
    /// </summary>
    /// <param name="exception">The <see cref="CellDirectoryConflictException"/> that the directory raised.</param>
    /// <returns>The <see cref="ProblemHttpResult"/> that names the reason.</returns>
    private static ProblemHttpResult ConflictProblem(CellDirectoryConflictException exception) =>
        TypedResults.Problem(detail: exception.Message, statusCode: StatusCodes.Status409Conflict);
}
