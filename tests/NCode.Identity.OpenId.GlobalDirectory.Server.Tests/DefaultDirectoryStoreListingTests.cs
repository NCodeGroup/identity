// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class DefaultDirectoryStoreListingTests : DefaultDirectoryStoreTestBase
{
    private const string TargetCellName = "cell-b";
    private const string ThirdTenantId = "tenant-3";
    private const string ThirdTeamId = "team-3";

    private async ValueTask RegisterCellsAsync(CancellationToken cancellationToken = default)
    {
        var cellA = new CellDescriptor
        {
            Name = CellName,
            Region = CellRegion,
            Kind = CellKinds.Shared,
            ManagementUrl = "https://cell-a.example/",
        };
        await ReportCellAsync(cellA, cancellationToken);

        var cellB = new CellDescriptor
        {
            Name = TargetCellName,
            Region = CellRegion,
            Kind = CellKinds.Shared,
            ManagementUrl = "https://cell-b.example/",
        };
        await ReportCellAsync(cellB, cancellationToken);
    }

    private async ValueTask OfferMoveAsync(
        string tenantId,
        CancellationToken cancellationToken = default
    )
    {
        var result = await Tenants.OfferMoveAsync(
            tenantId,
            CellName,
            TargetCellName,
            cancellationToken
        );
        Assert.True(result.IsOffered);
    }

    private async ValueTask RetireTenantAsync(
        string tenantId,
        string? issuer = null,
        CancellationToken cancellationToken = default
    )
    {
        var retirement = new TenantRetirement { TenantId = tenantId, Issuer = issuer };
        await Tenants.RetireAsync(retirement, cancellationToken);
    }

    #region ListMoveOffersAsync Tests

    [Fact]
    public async Task ListMoveOffersAsync_ListsEachUnexpiredOfferWithItsCellsAndTimes()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync("Tenant-1", Issuer);
        await OfferMoveAsync("tenant-1");

        var page = await Tenants.ListMoveOffersAsync(null, 10, CancellationToken.None);

        Assert.Null(page.Continuation);
        var item = Assert.Single(page.Items);
        Assert.Equal("Tenant-1", item.TenantId);
        Assert.Equal(CellName, item.FromCell);
        Assert.Equal(TargetCellName, item.ToCell);
        var now = TimeProvider.GetUtcNow();
        var expiresWhen = now.AddHours(1);
        Assert.Equal(now, item.CreatedWhen);
        Assert.Equal(expiresWhen, item.ExpiresWhen);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenNoOfferExists_ReturnsAnEmptyLastPage()
    {
        await RegisterCellsAsync();

        var page = await Tenants.ListMoveOffersAsync(null, 10, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenAnOfferHasExpired_NeverListsIt()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await ReserveAndPlaceAsync(OtherTenantId, OtherIssuer);
        await OfferMoveAsync(TenantId);
        TimeProvider.Advance(TimeSpan.FromHours(2));
        await OfferMoveAsync(OtherTenantId);

        var page = await Tenants.ListMoveOffersAsync(null, 10, CancellationToken.None);

        Assert.Null(page.Continuation);
        var item = Assert.Single(page.Items);
        Assert.Equal(OtherTenantId, item.TenantId);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenTheOffersSpanPages_ListsEachUnexpiredOfferOnceInIdentifierOrder()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await ReserveAndPlaceAsync(OtherTenantId, OtherIssuer);
        await ReserveAndPlaceAsync(ThirdTenantId, FreeIssuer);
        await OfferMoveAsync(OtherTenantId);
        TimeProvider.Advance(TimeSpan.FromHours(2));
        await OfferMoveAsync(ThirdTenantId);
        await OfferMoveAsync(TenantId);

        var firstPage = await Tenants.ListMoveOffersAsync(null, 1, CancellationToken.None);

        var firstTenantIds = firstPage.Items.Select(x => x.TenantId).ToList();
        Assert.Equal([TenantId], firstTenantIds);
        Assert.Equal(TenantId, firstPage.Continuation);

        var secondPage = await Tenants.ListMoveOffersAsync(
            firstPage.Continuation,
            1,
            CancellationToken.None
        );

        Assert.Empty(secondPage.Items);
        Assert.Equal(OtherTenantId, secondPage.Continuation);

        var thirdPage = await Tenants.ListMoveOffersAsync(
            secondPage.Continuation,
            1,
            CancellationToken.None
        );

        var thirdTenantIds = thirdPage.Items.Select(x => x.TenantId).ToList();
        Assert.Equal([ThirdTenantId], thirdTenantIds);
        Assert.Null(thirdPage.Continuation);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenAnOfferExpiresAtTheTimeOfTheCall_DoesNotListIt()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(TenantId);
        TimeProvider.Advance(TimeSpan.FromHours(1));

        var page = await Tenants.ListMoveOffersAsync(null, 10, CancellationToken.None);

        Assert.Empty(page.Items);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenAnOfferExpiresOneTickAfterTheTimeOfTheCall_ListsIt()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(TenantId);
        TimeProvider.Advance(TimeSpan.FromHours(1) - TimeSpan.FromTicks(1));

        var page = await Tenants.ListMoveOffersAsync(null, 10, CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(TenantId, item.TenantId);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenExpiredOffersFillTheBatch_ReturnsAShortPageWithAContinuation()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await ReserveAndPlaceAsync(OtherTenantId, OtherIssuer);
        await ReserveAndPlaceAsync(ThirdTenantId, FreeIssuer);
        await OfferMoveAsync(TenantId);
        await OfferMoveAsync(OtherTenantId);
        TimeProvider.Advance(TimeSpan.FromHours(2));
        await OfferMoveAsync(ThirdTenantId);

        var firstPage = await Tenants.ListMoveOffersAsync(null, 2, CancellationToken.None);

        Assert.Empty(firstPage.Items);
        Assert.Equal(OtherTenantId, firstPage.Continuation);

        var secondPage = await Tenants.ListMoveOffersAsync(
            firstPage.Continuation,
            2,
            CancellationToken.None
        );

        var secondTenantIds = secondPage.Items.Select(x => x.TenantId).ToList();
        Assert.Equal([ThirdTenantId], secondTenantIds);
        Assert.Null(secondPage.Continuation);
    }

    [Fact]
    public async Task ListMoveOffersAsync_WhenTheLimitIsBelowOne_Throws()
    {
        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await Tenants.ListMoveOffersAsync(null, 0, CancellationToken.None)
        );

        Assert.Equal("limit", exception.ParamName);
    }

    #endregion

    #region ListRetiredTenantIdsAsync Tests

    [Fact]
    public async Task ListRetiredTenantIdsAsync_ListsOnlyRetiredTenantsWithTheirRetirementTime()
    {
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await ReserveAndPlaceAsync(OtherTenantId, OtherIssuer);
        var reserved = await ReserveAsync(ThirdTenantId, FreeIssuer);
        Assert.True(reserved.IsReserved);
        TimeProvider.Advance(TimeSpan.FromMinutes(5));
        await RetireTenantAsync(TenantId, Issuer);

        var page = await Tenants.ListRetiredTenantIdsAsync(null, 10, CancellationToken.None);

        Assert.Null(page.Continuation);
        var item = Assert.Single(page.Items);
        var now = TimeProvider.GetUtcNow();
        Assert.Equal(TenantId, item.TenantId);
        Assert.Equal(now, item.RetiredWhen);
        Assert.Equal([Issuer], item.RetiredIssuers);
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheTenantChangedItsIssuerAndWasRetired_ListsEveryIssuerItGaveUp()
    {
        await ReserveAndPlaceAsync(TenantId, Issuer);
        var issuerChange = new TenantIssuerChange
        {
            TenantId = TenantId,
            PreviousIssuer = Issuer,
            Issuer = FreeIssuer,
        };
        var change = await Tenants.ChangeIssuerAsync(issuerChange, CancellationToken.None);
        Assert.True(change.IsReserved);
        await RetireTenantAsync(TenantId);

        var page = await Tenants.ListRetiredTenantIdsAsync(null, 10, CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(TenantId, item.TenantId);
        Assert.Equal([Issuer, FreeIssuer], item.RetiredIssuers);
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheTenantsSpanPages_ListsEachOnceInIdentifierOrder()
    {
        await RetireTenantAsync(ThirdTenantId);
        await RetireTenantAsync(TenantId);
        await RetireTenantAsync(OtherTenantId);

        var firstPage = await Tenants.ListRetiredTenantIdsAsync(null, 2, CancellationToken.None);

        var firstTenantIds = firstPage.Items.Select(x => x.TenantId);
        Assert.Equal([TenantId, OtherTenantId], firstTenantIds);
        Assert.Equal(OtherTenantId, firstPage.Continuation);

        var secondPage = await Tenants.ListRetiredTenantIdsAsync(
            firstPage.Continuation,
            2,
            CancellationToken.None
        );

        var secondTenantIds = secondPage.Items.Select(x => x.TenantId);
        Assert.Equal([ThirdTenantId], secondTenantIds);
        Assert.Null(secondPage.Continuation);
    }

    [Fact]
    public async Task ListRetiredTenantIdsAsync_WhenTheLimitIsBelowOne_Throws()
    {
        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await Tenants.ListRetiredTenantIdsAsync(null, 0, CancellationToken.None)
        );

        Assert.Equal("limit", exception.ParamName);
    }

    #endregion

    #region ListRetiredTeamIdsAsync Tests

    [Fact]
    public async Task ListRetiredTeamIdsAsync_ListsOnlyRetiredTeamsWithTheirRetirementTime()
    {
        var reserved = await Teams.ReserveAsync("team-reserved", CancellationToken.None);
        Assert.True(reserved.IsReserved);
        await PublishTeamAsync("team-published");
        TimeProvider.Advance(TimeSpan.FromMinutes(5));
        await Teams.RetireAsync("team-retired", CancellationToken.None);

        var page = await Teams.ListRetiredTeamIdsAsync(null, 10, CancellationToken.None);

        Assert.Null(page.Continuation);
        var item = Assert.Single(page.Items);
        var now = TimeProvider.GetUtcNow();
        Assert.Equal("team-retired", item.TeamId);
        Assert.Equal(now, item.RetiredWhen);
    }

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenAPublishedTeamIsRetired_ListsItWithTheTimeOfItsRetirement()
    {
        await PublishTeamAsync("team-1");
        TimeProvider.Advance(TimeSpan.FromMinutes(5));
        await Teams.RetireAsync("team-1", CancellationToken.None);

        var page = await Teams.ListRetiredTeamIdsAsync(null, 10, CancellationToken.None);

        var item = Assert.Single(page.Items);
        var now = TimeProvider.GetUtcNow();
        Assert.Equal("team-1", item.TeamId);
        Assert.Equal(now, item.RetiredWhen);
    }

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenTheTeamsSpanPages_ListsEachOnceInIdentifierOrder()
    {
        await Teams.RetireAsync(ThirdTeamId, CancellationToken.None);
        await Teams.RetireAsync("team-1", CancellationToken.None);
        await Teams.RetireAsync("team-2", CancellationToken.None);

        var firstPage = await Teams.ListRetiredTeamIdsAsync(null, 2, CancellationToken.None);

        var firstTeamIds = firstPage.Items.Select(x => x.TeamId);
        Assert.Equal(["team-1", "team-2"], firstTeamIds);
        Assert.Equal("team-2", firstPage.Continuation);

        var secondPage = await Teams.ListRetiredTeamIdsAsync(
            firstPage.Continuation,
            2,
            CancellationToken.None
        );

        var secondTeamIds = secondPage.Items.Select(x => x.TeamId);
        Assert.Equal([ThirdTeamId], secondTeamIds);
        Assert.Null(secondPage.Continuation);
    }

    [Fact]
    public async Task ListRetiredTeamIdsAsync_WhenTheLimitIsBelowOne_Throws()
    {
        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await Teams.ListRetiredTeamIdsAsync(null, 0, CancellationToken.None)
        );

        Assert.Equal("limit", exception.ParamName);
    }

    #endregion
}
