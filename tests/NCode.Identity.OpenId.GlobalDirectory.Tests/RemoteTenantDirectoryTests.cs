// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Tests;

public class RemoteTenantDirectoryTests : RemoteDirectoryTestBase
{
    private const string ConflictBody =
        """{"type":"about:blank","title":"Conflict","status":409,"detail":"The issuer is held by another tenant."}""";

    private const string NotFoundBody =
        """{"type":"about:blank","title":"Not Found","status":404,"detail":"The directory has no record of tenant 'acme'."}""";

    private static TenantReservation Reservation { get; } =
        new()
        {
            TenantId = "tenant-1",
            Issuer = "https://tenant-1.example.test",
            Cell = "cell-a",
        };

    private static TenantIssuerChange IssuerChange { get; } =
        new()
        {
            TenantId = "tenant-1",
            PreviousIssuer = "https://tenant-1.example.test",
            Issuer = "https://login.tenant-1.example.test",
        };

    private static JsonSerializerOptions WireOptions { get; } = new(JsonSerializerDefaults.Web);

    #region ReserveAsync Tests

    [Fact]
    public async Task ReserveAsync_WhenDirectoryAnswersOk_ReturnsReserved()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ReserveAsync(Reservation, CancellationToken.None);

        Assert.True(result.IsReserved);
    }

    [Fact]
    public async Task ReserveAsync_WhenDirectoryAnswersOk_PostsTheReservationWithTheBearerToken()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await directory.ReserveAsync(Reservation, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/tenants/reserve",
            request.RequestUri?.AbsoluteUri
        );
        Assert.Equal($"Bearer {AccessToken}", request.Authorization);
        Assert.NotNull(request.Body);
        Assert.Equal(
            Reservation,
            JsonSerializer.Deserialize<TenantReservation>(request.Body, WireOptions)
        );
    }

    [Fact]
    public async Task ReserveAsync_WhenDirectoryAnswersConflict_ReturnsConflictWithTheProblemDetail()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, ConflictBody);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ReserveAsync(Reservation, CancellationToken.None);

        Assert.False(result.IsReserved);
        Assert.Equal("The issuer is held by another tenant.", result.ConflictDetail);
    }

    [Fact]
    public async Task ReserveAsync_WhenConflictCarriesNoProblemDetail_ReturnsConflictWithTheFallback()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, "not json");
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ReserveAsync(Reservation, CancellationToken.None);

        Assert.False(result.IsReserved);
        Assert.Equal("The directory refused to reserve a tenant.", result.ConflictDetail);
    }

    [Fact]
    public async Task ReserveAsync_WhenDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ReserveAsync(Reservation, CancellationToken.None)
        );
    }

    [Fact]
    public async Task ReserveAsync_WhenTheRequestTimesOut_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Throw(
            new TaskCanceledException("The request timed out.", new TimeoutException())
        );
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var exception = await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ReserveAsync(Reservation, CancellationToken.None)
        );

        Assert.IsType<TaskCanceledException>(exception.InnerException);
    }

    [Fact]
    public async Task ReserveAsync_WhenTheConnectionIsRefused_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Throw(new HttpRequestException("Connection refused."));
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var exception = await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ReserveAsync(Reservation, CancellationToken.None)
        );

        Assert.IsType<HttpRequestException>(exception.InnerException);
    }

    #endregion

    #region ChangeIssuerAsync Tests

    [Fact]
    public async Task ChangeIssuerAsync_WhenDirectoryAnswersOk_ReturnsReserved()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ChangeIssuerAsync(IssuerChange, CancellationToken.None);

        Assert.True(result.IsReserved);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/tenants/change-issuer",
            request.RequestUri?.AbsoluteUri
        );
        Assert.NotNull(request.Body);
        Assert.Equal(
            IssuerChange,
            JsonSerializer.Deserialize<TenantIssuerChange>(request.Body, WireOptions)
        );
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenDirectoryAnswersConflict_ReturnsConflictWithTheProblemDetail()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, ConflictBody);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ChangeIssuerAsync(IssuerChange, CancellationToken.None);

        Assert.False(result.IsReserved);
        Assert.Equal("The issuer is held by another tenant.", result.ConflictDetail);
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenDirectoryAnswersNotFound_ReturnsConflictWithTheProblemDetail()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.NotFound, NotFoundBody);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ChangeIssuerAsync(IssuerChange, CancellationToken.None);

        Assert.False(result.IsReserved);
        Assert.Equal("The directory has no record of tenant 'acme'.", result.ConflictDetail);
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ChangeIssuerAsync(IssuerChange, CancellationToken.None)
        );
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenTheRequestTimesOut_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Throw(
            new TaskCanceledException("The request timed out.", new TimeoutException())
        );
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ChangeIssuerAsync(IssuerChange, CancellationToken.None)
        );
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenTheConnectionIsRefused_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Throw(new HttpRequestException("Connection refused."));
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ChangeIssuerAsync(IssuerChange, CancellationToken.None)
        );
    }

    #endregion

    #region OfferMoveAsync Tests

    [Fact]
    public async Task OfferMoveAsync_WhenDirectoryAnswersNoContent_ReturnsOfferedAndPostsTheOfferWithTheBearerToken()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.NoContent);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.OfferMoveAsync(
            "tenant 1",
            "cell-a",
            "cell-b",
            CancellationToken.None
        );

        Assert.True(result.IsOffered);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/tenants/tenant%201/move-offers",
            request.RequestUri?.AbsoluteUri
        );
        Assert.Equal($"Bearer {AccessToken}", request.Authorization);
        Assert.NotNull(request.Body);
        Assert.Equal(
            new TenantMoveOfferRequest { ToCell = "cell-b" },
            JsonSerializer.Deserialize<TenantMoveOfferRequest>(request.Body, WireOptions)
        );
    }

    [Fact]
    public async Task OfferMoveAsync_WhenDirectoryAnswersConflict_ReturnsConflictWithTheProblemDetail()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, ConflictBody);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.OfferMoveAsync(
            "tenant-1",
            "cell-a",
            "cell-b",
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal("The issuer is held by another tenant.", result.ConflictDetail);
    }

    [Fact]
    public async Task OfferMoveAsync_WhenConflictCarriesNoProblemDetail_ReturnsConflictWithTheFallback()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, "not json");
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.OfferMoveAsync(
            "tenant-1",
            "cell-a",
            "cell-b",
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal("The directory refused to record a move offer.", result.ConflictDetail);
    }

    [Fact]
    public async Task OfferMoveAsync_WhenDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.OfferMoveAsync("tenant-1", "cell-a", "cell-b", CancellationToken.None)
        );
    }

    #endregion

    #region MoveAsync Tests

    [Fact]
    public async Task MoveAsync_WhenDirectoryAnswersOk_ReturnsMovedAndPostsTheMoveWithTheBearerToken()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.MoveAsync(
            "tenant 1",
            "cell-a",
            "cell-b",
            CancellationToken.None
        );

        Assert.True(result.IsMoved);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/tenants/tenant%201/move?fromCell=cell-a&toCell=cell-b",
            request.RequestUri?.AbsoluteUri
        );
        Assert.Equal($"Bearer {AccessToken}", request.Authorization);
    }

    [Fact]
    public async Task MoveAsync_WhenDirectoryAnswersConflict_ReturnsConflictWithTheProblemDetail()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, ConflictBody);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.MoveAsync(
            "tenant-1",
            "cell-a",
            "cell-b",
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal("The issuer is held by another tenant.", result.ConflictDetail);
    }

    [Fact]
    public async Task MoveAsync_WhenConflictCarriesNoProblemDetail_ReturnsConflictWithTheFallback()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Conflict, "not json");
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.MoveAsync(
            "tenant-1",
            "cell-a",
            "cell-b",
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal("The directory refused to move a tenant.", result.ConflictDetail);
    }

    [Fact]
    public async Task MoveAsync_WhenDirectoryAnswersUnprocessableEntity_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.UnprocessableEntity);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.MoveAsync("tenant-1", "cell-a", "cell-b", CancellationToken.None)
        );
    }

    [Fact]
    public async Task MoveAsync_WhenDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.MoveAsync("tenant-1", "cell-a", "cell-b", CancellationToken.None)
        );
    }

    #endregion

    #region GetPlacementOrDefaultAsync Tests

    [Fact]
    public async Task GetPlacementOrDefaultAsync_WhenDirectoryAnswersNotFound_ReturnsNull()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.NotFound);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.GetPlacementOrDefaultAsync("tenant-1", CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPlacementOrDefaultAsync_WhenDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.GetPlacementOrDefaultAsync("tenant-1", CancellationToken.None)
        );
    }

    #endregion

    #region ListCellTenantsOrDefaultAsync Tests

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheDirectoryAnswersOk_GetsTheCellTenantsRouteAndReturnsThePage()
    {
        const string body =
            """{"items":[{"tenantId":"tenant-1","issuer":"https://op.example/tenant-1","teamId":"team-1","state":"placed","retiredIssuers":["https://op.example/old"]}],"continuation":"tenant-1"}""";
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, body);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ListCellTenantsOrDefaultAsync(
            "cell-b",
            "tenant-0",
            50,
            CancellationToken.None
        );

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/cells/cell-b/tenants?limit=50&after=tenant-0",
            request.RequestUri?.AbsoluteUri
        );
        Assert.NotNull(result);
        Assert.Equal("tenant-1", result.Continuation);
        var tenant = Assert.Single(result.Items);
        Assert.Equal("tenant-1", tenant.TenantId);
        Assert.Equal("https://op.example/tenant-1", tenant.Issuer);
        Assert.Equal("team-1", tenant.TeamId);
        Assert.Equal(CellTenantStates.Placed, tenant.State);
        Assert.Equal(["https://op.example/old"], tenant.RetiredIssuers);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenNoContinuationIsGiven_SendsNoAfter()
    {
        const string body = """{"items":[],"continuation":null}""";
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, body);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await directory.ListCellTenantsOrDefaultAsync(
            "cell-b",
            continuation: null,
            10,
            CancellationToken.None
        );

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://directory.example.test/directory/v1/cells/cell-b/tenants?limit=10",
            request.RequestUri?.AbsoluteUri
        );
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheDirectoryAnswersNotFound_ReturnsNull()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.NotFound);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.ListCellTenantsOrDefaultAsync(
            "cell-b",
            continuation: null,
            10,
            CancellationToken.None
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ListCellTenantsOrDefaultAsync(
                "cell-b",
                continuation: null,
                10,
                CancellationToken.None
            )
        );
    }

    #endregion

    #region GetRetiredIssuerHolderOrDefaultAsync Tests

    [Fact]
    public async Task GetRetiredIssuerHolderOrDefaultAsync_WhenTheDirectoryAnswersOk_GetsTheRetiredIssuersRouteAndReturnsTheHolder()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "\"tenant-1\"");
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        var result = await directory.GetRetiredIssuerHolderOrDefaultAsync(
            "https://op.example/tenant-1",
            CancellationToken.None
        );

        Assert.Equal("tenant-1", result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/directory/v1/retired-issuers", request.RequestUri?.AbsolutePath);
        Assert.Equal(
            "?issuer=https://op.example/tenant-1",
            Uri.UnescapeDataString(request.RequestUri?.Query ?? string.Empty)
        );
    }

    #endregion

    #region ListMoveOffersAsync Tests

    [Fact]
    public async Task ListMoveOffersAsync_WhenTheDirectoryAnswersOk_GetsTheRouteAndReturnsThePage()
    {
        const string body =
            """{"items":[{"tenantId":"Tenant-1","fromCell":"cell-a","toCell":"cell-b","createdWhen":"2026-01-02T03:04:05+00:00","expiresWhen":"2026-01-02T04:04:05+00:00"}],"continuation":"tenant-1"}""";
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, body);
        var directory = new RemoteTenantDirectory(CreateClient(handler));
        var expectedCreatedWhen = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        var expectedExpiresWhen = new DateTimeOffset(2026, 1, 2, 4, 4, 5, TimeSpan.Zero);

        var result = await directory.ListMoveOffersAsync("tenant-0", 50, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/tenant-move-offers?limit=50&after=tenant-0",
            request.RequestUri?.AbsoluteUri
        );
        Assert.Equal("tenant-1", result.Continuation);
        var offer = Assert.Single(result.Items);
        Assert.Equal("Tenant-1", offer.TenantId);
        Assert.Equal("cell-a", offer.FromCell);
        Assert.Equal("cell-b", offer.ToCell);
        Assert.Equal(expectedCreatedWhen, offer.CreatedWhen);
        Assert.Equal(expectedExpiresWhen, offer.ExpiresWhen);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenNoContinuationIsGiven_SendsNoAfter()
    {
        const string body = """{"items":[],"continuation":null}""";
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, body);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await directory.ListMoveOffersAsync(continuation: null, 10, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://directory.example.test/directory/v1/tenant-move-offers?limit=10",
            request.RequestUri?.AbsoluteUri
        );
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenTheDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ListMoveOffersAsync(continuation: null, 10, CancellationToken.None)
        );
    }

    #endregion

    #region ListRetiredTenantIdsAsync Tests

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheDirectoryAnswersOk_GetsTheRouteAndReturnsThePage()
    {
        const string body =
            """{"items":[{"tenantId":"Tenant-1","retiredWhen":"2026-01-02T03:04:05+00:00","retiredIssuers":["https://op.example/old","https://op.example/older"]}],"continuation":"tenant-1"}""";
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, body);
        var directory = new RemoteTenantDirectory(CreateClient(handler));
        var expectedRetiredWhen = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var result = await directory.ListRetiredTenantIdsAsync(
            "tenant-0",
            50,
            CancellationToken.None
        );

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://directory.example.test/directory/v1/retired-tenant-ids?limit=50&after=tenant-0",
            request.RequestUri?.AbsoluteUri
        );
        Assert.Equal("tenant-1", result.Continuation);
        var retired = Assert.Single(result.Items);
        Assert.Equal("Tenant-1", retired.TenantId);
        Assert.Equal(expectedRetiredWhen, retired.RetiredWhen);
        Assert.Equal(
            ["https://op.example/old", "https://op.example/older"],
            retired.RetiredIssuers
        );
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenNoContinuationIsGiven_SendsNoAfter()
    {
        const string body = """{"items":[],"continuation":null}""";
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, body);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await directory.ListRetiredTenantIdsAsync(continuation: null, 10, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            "https://directory.example.test/directory/v1/retired-tenant-ids?limit=10",
            request.RequestUri?.AbsoluteUri
        );
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheDirectoryAnswersServiceUnavailable_ThrowsDirectoryUnavailable()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.ServiceUnavailable);
        var directory = new RemoteTenantDirectory(CreateClient(handler));

        await Assert.ThrowsAsync<DirectoryUnavailableException>(async () =>
            await directory.ListRetiredTenantIdsAsync(
                continuation: null,
                10,
                CancellationToken.None
            )
        );
    }

    #endregion
}
