// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using NCode.Identity.Cryptography;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Management.Contracts;
using NCode.Identity.OpenId.Management.Contracts.GlobalDirectory;
using NCode.Identity.OpenId.Persistence;
using NCode.Identity.OpenId.Tenants;

namespace NCode.Identity.OpenId.Management.Endpoints.GlobalDirectory;

public sealed class GlobalDirectoryApiEndpointHandlerTests : IDisposable
{
    private const string MoveOffersCollection = "directory/tenant-move-offers";
    private const string RetiredTenantIdsCollection = "directory/retired-tenant-ids";
    private const string RetiredTeamIdsCollection = "directory/retired-team-ids";

    private MockRepository MockRepository { get; }
    private Mock<ITenantDirectory> MockTenantDirectory { get; }
    private Mock<ITeamDirectory> MockTeamDirectory { get; }
    private Mock<IAuthorizationService> MockAuthorizationService { get; }
    private Mock<ICryptoService> MockCryptoService { get; }
    private GlobalDirectoryApiEndpointHandler Handler { get; }

    public GlobalDirectoryApiEndpointHandlerTests()
    {
        MockRepository = new MockRepository(MockBehavior.Strict);
        MockTenantDirectory = MockRepository.Create<ITenantDirectory>();
        MockTeamDirectory = MockRepository.Create<ITeamDirectory>();
        MockAuthorizationService = MockRepository.Create<IAuthorizationService>();
        MockCryptoService = MockRepository.Create<ICryptoService>();
        Handler = CreateHandler(isControlPlane: true);
    }

    public void Dispose()
    {
        MockRepository.Verify();
    }

    #region Helpers

    private GlobalDirectoryApiEndpointHandler CreateHandler(bool isControlPlane) =>
        new(
            MockTenantDirectory.Object,
            MockTeamDirectory.Object,
            TestPageCursorProtector.Instance,
            MockAuthorizationService.Object,
            MockCryptoService.Object,
            Options.Create(new CellOptions { IsControlPlane = isControlPlane })
        );

    private static DefaultHttpContext CreateHttpContext(bool authenticated)
    {
        var principal = authenticated
            ? new ClaimsPrincipal(new ClaimsIdentity(authenticationType: "test"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        var httpContext = new DefaultHttpContext { User = principal };
        if (authenticated)
        {
            httpContext.Features.Set<IManagementCallerFeature>(
                new DefaultManagementCallerFeature(principal)
            );
        }

        httpContext.Features.Set<IOpenIdContextFeature>(
            Mock.Of<IOpenIdContextFeature>(feature =>
                feature.OpenIdContext
                == Mock.Of<OpenIdContext>(context =>
                    context.Tenant == Mock.Of<OpenIdTenant>(tenant => tenant.TenantId == "root")
                )
            )
        );
        return httpContext;
    }

    private void SetupAuthorization(bool succeeds)
    {
        var result = succeeds ? AuthorizationResult.Success() : AuthorizationResult.Failed();
        MockAuthorizationService
            .Setup(x =>
                x.AuthorizeAsync(
                    It.IsAny<ClaimsPrincipal>(),
                    It.IsAny<object?>(),
                    It.IsAny<IEnumerable<IAuthorizationRequirement>>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();
    }

    private void SetupListMoveOffers(
        string? continuation,
        int limit,
        DirectoryPage<TenantMoveOffer> page
    ) =>
        MockTenantDirectory
            .Setup(x => x.ListMoveOffersAsync(continuation, limit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page)
            .Verifiable();

    private void SetupListMoveOffersUnavailable() =>
        MockTenantDirectory
            .Setup(x => x.ListMoveOffersAsync(null, 50, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DirectoryUnavailableException("The directory is down."))
            .Verifiable();

    private void SetupListRetiredTenantIds(DirectoryPage<RetiredTenantId> page) =>
        MockTenantDirectory
            .Setup(x => x.ListRetiredTenantIdsAsync(null, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page)
            .Verifiable();

    private void SetupListRetiredTenantIdsUnavailable() =>
        MockTenantDirectory
            .Setup(x => x.ListRetiredTenantIdsAsync(null, 50, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DirectoryUnavailableException("The directory is down."))
            .Verifiable();

    private void SetupListRetiredTeamIds(DirectoryPage<RetiredTeamId> page) =>
        MockTeamDirectory
            .Setup(x => x.ListRetiredTeamIdsAsync(null, 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page)
            .Verifiable();

    private void SetupListRetiredTeamIdsUnavailable() =>
        MockTeamDirectory
            .Setup(x => x.ListRetiredTeamIdsAsync(null, 50, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DirectoryUnavailableException("The directory is down."))
            .Verifiable();

    private static TenantMoveOffer CreateMoveOffer(string tenantId) =>
        new()
        {
            TenantId = tenantId,
            FromCell = "cell-a",
            ToCell = "cell-b",
            CreatedWhen = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            ExpiresWhen = new DateTimeOffset(2026, 1, 3, 3, 4, 5, TimeSpan.Zero),
        };

    private static RetiredTenantId CreateRetiredTenantId(string tenantId) =>
        new()
        {
            TenantId = tenantId,
            RetiredWhen = new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero),
            RetiredIssuers = [$"https://{tenantId}.example.com"],
        };

    private static RetiredTeamId CreateRetiredTeamId(string teamId) =>
        new()
        {
            TeamId = teamId,
            RetiredWhen = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero),
        };

    private static DirectoryPage<TenantMoveOffer> CreateEmptyMoveOfferPage() =>
        new() { Items = [] };

    #endregion

    #region ListTenantMoveOffersAsync Tests

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheCallerIsAnonymous_Returns401WithoutReadingTheDirectory()
    {
        SetupAuthorization(succeeds: false);
        var httpContext = CreateHttpContext(authenticated: false);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheCallerIsNotAuthorized_Returns403WithoutReadingTheDirectory()
    {
        SetupAuthorization(succeeds: false);
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheDirectoryIsUnavailable_Returns503WithRetryAfter()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffersUnavailable();
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
        var retryAfter = httpContext.Response.Headers.RetryAfter.ToString();
        Assert.Equal($"{GlobalDirectoryProtocol.UnavailableRetryAfterSeconds}", retryAfter);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheDirectoryListsAPage_ReturnsTheItemsAndAProtectedContinuationToken()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(
            continuation: null,
            limit: 50,
            page: new DirectoryPage<TenantMoveOffer>
            {
                Items = [CreateMoveOffer("tenant-1"), CreateMoveOffer("tenant-2")],
                Continuation = "tenant-2",
            }
        );
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(
            result
        );
        var collection = Assert.IsType<CollectionResource<TenantMoveOfferResource>>(json.Value);
        Assert.Equal(["tenant-1", "tenant-2"], collection.Items.Select(x => x.TenantId));
        var token = Assert.IsType<string>(collection.ContinuationToken);
        Assert.NotEqual("tenant-2", token);
        var continuation = DirectoryPageCursor.UnprotectOrDefault(
            TestPageCursorProtector.Instance,
            MoveOffersCollection,
            token
        );
        Assert.Equal("tenant-2", continuation);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheLastPageIsListed_ReturnsNoContinuationToken()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(continuation: null, limit: 50, page: CreateEmptyMoveOfferPage());
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(
            result
        );
        var collection = Assert.IsType<CollectionResource<TenantMoveOfferResource>>(json.Value);
        Assert.Empty(collection.Items);
        Assert.Null(collection.ContinuationToken);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheCursorReads_PassesTheDirectoryContinuation()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(continuation: "tenant-1", limit: 50, page: CreateEmptyMoveOfferPage());
        var cursor = DirectoryPageCursor.Protect(
            TestPageCursorProtector.Instance,
            MoveOffersCollection,
            "tenant-1"
        );
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor,
            limit: null,
            CancellationToken.None
        );

        Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(result);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheCursorDoesNotRead_StartsTheList()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(continuation: null, limit: 50, page: CreateEmptyMoveOfferPage());
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            "not-a-cursor",
            limit: null,
            CancellationToken.None
        );

        Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(result);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheCursorWasIssuedForAnotherCollection_StartsTheList()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(continuation: null, limit: 50, page: CreateEmptyMoveOfferPage());
        var cursor = DirectoryPageCursor.Protect(
            TestPageCursorProtector.Instance,
            RetiredTenantIdsCollection,
            "tenant-1"
        );
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor,
            limit: null,
            CancellationToken.None
        );

        Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(result);
    }

    [Fact]
    public async Task ListTenantMoveOffersAsync_WhenTheLimitIsAboveTheMaximum_AsksTheDirectoryForAHundred()
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(continuation: null, limit: 100, page: CreateEmptyMoveOfferPage());
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit: 500,
            CancellationToken.None
        );

        Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(result);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 100)]
    [InlineData(101, 100)]
    public async Task ListTenantMoveOffersAsync_WhenTheLimitIsAtAnEdge_AsksTheDirectoryForTheClampedLimit(
        int limit,
        int expectedLimit
    )
    {
        SetupAuthorization(succeeds: true);
        SetupListMoveOffers(
            continuation: null,
            limit: expectedLimit,
            page: CreateEmptyMoveOfferPage()
        );
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListTenantMoveOffersAsync(
            httpContext,
            cursor: null,
            limit,
            CancellationToken.None
        );

        Assert.IsType<JsonHttpResult<CollectionResource<TenantMoveOfferResource>>>(result);
    }

    #endregion

    #region ToTenantMoveOfferResource Tests

    [Fact]
    public void ToTenantMoveOfferResource_Always_CopiesTheOffer()
    {
        var offer = CreateMoveOffer("tenant-1");

        var resource = Handler.ToTenantMoveOfferResource(offer);

        Assert.Equal("tenant-1", resource.TenantId);
        Assert.Equal("cell-a", resource.FromCell);
        Assert.Equal("cell-b", resource.ToCell);
        Assert.Equal(offer.CreatedWhen, resource.CreatedWhen);
        Assert.Equal(offer.ExpiresWhen, resource.ExpiresWhen);
    }

    #endregion

    #region ListRetiredTenantIdsAsync Tests

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheCallerIsAnonymous_Returns401WithoutReadingTheDirectory()
    {
        SetupAuthorization(succeeds: false);
        var httpContext = CreateHttpContext(authenticated: false);

        var result = await Handler.ListRetiredTenantIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheCallerIsNotAuthorized_Returns403WithoutReadingTheDirectory()
    {
        SetupAuthorization(succeeds: false);
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListRetiredTenantIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheDirectoryIsUnavailable_Returns503WithRetryAfter()
    {
        SetupAuthorization(succeeds: true);
        SetupListRetiredTenantIdsUnavailable();
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListRetiredTenantIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
        var retryAfter = httpContext.Response.Headers.RetryAfter.ToString();
        Assert.Equal($"{GlobalDirectoryProtocol.UnavailableRetryAfterSeconds}", retryAfter);
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheDirectoryListsAPage_ReturnsTheItemsAndAProtectedContinuationToken()
    {
        SetupAuthorization(succeeds: true);
        SetupListRetiredTenantIds(
            new DirectoryPage<RetiredTenantId>
            {
                Items = [CreateRetiredTenantId("tenant-1"), CreateRetiredTenantId("tenant-2")],
                Continuation = "tenant-2",
            }
        );
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListRetiredTenantIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<RetiredTenantIdResource>>>(
            result
        );
        var collection = Assert.IsType<CollectionResource<RetiredTenantIdResource>>(json.Value);
        Assert.Equal(["tenant-1", "tenant-2"], collection.Items.Select(x => x.TenantId));
        var token = Assert.IsType<string>(collection.ContinuationToken);
        Assert.NotEqual("tenant-2", token);
        var continuation = DirectoryPageCursor.UnprotectOrDefault(
            TestPageCursorProtector.Instance,
            RetiredTenantIdsCollection,
            token
        );
        Assert.Equal("tenant-2", continuation);
    }

    #endregion

    #region ToRetiredTenantIdResource Tests

    [Fact]
    public void ToRetiredTenantIdResource_Always_CopiesTheRetiredIdentifier()
    {
        var id = CreateRetiredTenantId("tenant-1");

        var resource = Handler.ToRetiredTenantIdResource(id);

        Assert.Equal("tenant-1", resource.TenantId);
        Assert.Equal(id.RetiredWhen, resource.RetiredWhen);
        Assert.Equal(["https://tenant-1.example.com"], resource.RetiredIssuers);
    }

    #endregion

    #region ListRetiredTeamIdsAsync Tests

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenTheCallerIsAnonymous_Returns401WithoutReadingTheDirectory()
    {
        SetupAuthorization(succeeds: false);
        var httpContext = CreateHttpContext(authenticated: false);

        var result = await Handler.ListRetiredTeamIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
    }

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenTheCallerIsNotAuthorized_Returns403WithoutReadingTheDirectory()
    {
        SetupAuthorization(succeeds: false);
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListRetiredTeamIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenTheDirectoryIsUnavailable_Returns503WithRetryAfter()
    {
        SetupAuthorization(succeeds: true);
        SetupListRetiredTeamIdsUnavailable();
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListRetiredTeamIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
        var retryAfter = httpContext.Response.Headers.RetryAfter.ToString();
        Assert.Equal($"{GlobalDirectoryProtocol.UnavailableRetryAfterSeconds}", retryAfter);
    }

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenTheDirectoryListsAPage_ReturnsTheItemsAndAProtectedContinuationToken()
    {
        SetupAuthorization(succeeds: true);
        SetupListRetiredTeamIds(
            new DirectoryPage<RetiredTeamId>
            {
                Items = [CreateRetiredTeamId("team-1"), CreateRetiredTeamId("team-2")],
                Continuation = "team-2",
            }
        );
        var httpContext = CreateHttpContext(authenticated: true);

        var result = await Handler.ListRetiredTeamIdsAsync(
            httpContext,
            cursor: null,
            limit: null,
            CancellationToken.None
        );

        var json = Assert.IsType<JsonHttpResult<CollectionResource<RetiredTeamIdResource>>>(result);
        var collection = Assert.IsType<CollectionResource<RetiredTeamIdResource>>(json.Value);
        Assert.Equal(["team-1", "team-2"], collection.Items.Select(x => x.TeamId));
        var token = Assert.IsType<string>(collection.ContinuationToken);
        Assert.NotEqual("team-2", token);
        var continuation = DirectoryPageCursor.UnprotectOrDefault(
            TestPageCursorProtector.Instance,
            RetiredTeamIdsCollection,
            token
        );
        Assert.Equal("team-2", continuation);
    }

    #endregion

    #region ToRetiredTeamIdResource Tests

    [Fact]
    public void ToRetiredTeamIdResource_Always_CopiesTheRetiredIdentifier()
    {
        var id = CreateRetiredTeamId("team-1");

        var resource = Handler.ToRetiredTeamIdResource(id);

        Assert.Equal("team-1", resource.TeamId);
        Assert.Equal(id.RetiredWhen, resource.RetiredWhen);
    }

    #endregion

    #region Map Tests

    [Theory]
    [InlineData("GET", "/directory/tenant-move-offers", new[] { 400, 401, 403, 503 })]
    [InlineData("GET", "/directory/retired-tenant-ids", new[] { 400, 401, 403, 503 })]
    [InlineData("GET", "/directory/retired-team-ids", new[] { 400, 401, 403, 503 })]
    public async Task Map_Always_DeclaresAndDescribesEveryProblemARouteAnswers(
        string httpMethod,
        string routePattern,
        int[] statusCodes
    )
    {
        var declared = await EndpointProblemMetadata.ReadStatusCodesAsync(
            Handler,
            httpMethod,
            routePattern,
            CancellationToken.None
        );
        var undescribed = await EndpointProblemMetadata.ReadUndescribedStatusCodesAsync(
            Handler,
            httpMethod,
            routePattern,
            CancellationToken.None
        );

        Assert.Equal(statusCodes, declared);
        Assert.Empty(undescribed);
    }

    [Fact]
    public void Map_OnTheControlPlane_MapsTheDirectoryRoutes()
    {
        var routes = MapRoutes(CreateHandler(isControlPlane: true));

        Assert.Equal(
            [
                "/directory/retired-team-ids",
                "/directory/retired-tenant-ids",
                "/directory/tenant-move-offers",
            ],
            routes
        );
    }

    [Fact]
    public void Map_OnAnotherCell_MapsNoRoute()
    {
        var routes = MapRoutes(CreateHandler(isControlPlane: false));

        Assert.Empty(routes);
    }

    private static string[] MapRoutes(GlobalDirectoryApiEndpointHandler handler)
    {
        var app = WebApplication.CreateSlimBuilder().Build();
        handler.Map(app);

        return
        [
            .. ((IEndpointRouteBuilder)app)
                .DataSources.SelectMany(dataSource => dataSource.Endpoints)
                .OfType<RouteEndpoint>()
                .Select(endpoint => endpoint.RoutePattern.RawText?.TrimEnd('/') ?? string.Empty)
                .Order(StringComparer.Ordinal),
        ];
    }

    #endregion
}
