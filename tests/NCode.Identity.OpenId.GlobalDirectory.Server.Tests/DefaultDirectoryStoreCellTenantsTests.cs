// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class DefaultDirectoryStoreCellTenantsTests : DefaultDirectoryStoreTestBase
{
    private const string OtherCellName = "cell-b";
    private const string TeamId = "team-1";

    private async ValueTask RegisterCellsAsync(CancellationToken cancellationToken = default)
    {
        await ReportCellAsync(
            new CellDescriptor
            {
                Name = CellName,
                Region = CellRegion,
                Kind = CellKinds.Shared,
                ManagementUrl = "https://cell-a.example/",
            },
            cancellationToken
        );
        await ReportCellAsync(
            new CellDescriptor
            {
                Name = OtherCellName,
                Region = CellRegion,
                Kind = CellKinds.Shared,
                ManagementUrl = "https://cell-b.example/",
            },
            cancellationToken
        );
    }

    private async ValueTask ReserveInOtherCellAsync(
        string tenantId,
        string issuer,
        CancellationToken cancellationToken = default
    )
    {
        var result = await Tenants.ReserveAsync(
            new TenantReservation
            {
                TenantId = tenantId,
                Issuer = issuer,
                Cell = OtherCellName,
            },
            cancellationToken
        );
        Assert.True(result.IsReserved);
    }

    #region ListCellTenantsOrDefaultAsync Tests

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheCellIsUnknown_ReturnsNull()
    {
        await RegisterCellsAsync();

        var page = await Tenants.ListCellTenantsOrDefaultAsync(
            "unknown",
            null,
            10,
            CancellationToken.None
        );

        Assert.Null(page);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheCellHoldsNoTenants_ReturnsAnEmptyLastPage()
    {
        await RegisterCellsAsync();

        var page = await Tenants.ListCellTenantsOrDefaultAsync(
            OtherCellName,
            null,
            10,
            CancellationToken.None
        );

        Assert.NotNull(page);
        Assert.Empty(page.Items);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_ListsTheReservedAndPlacedTenantsOfTheCellOnly()
    {
        await RegisterCellsAsync();
        await PublishTeamAsync(TeamId);
        var reserved = await ReserveAsync(TenantId, Issuer);
        Assert.True(reserved.IsReserved);
        await ReserveAndPlaceAsync(OtherTenantId, OtherIssuer, TeamId);
        await ReserveAndPlaceAsync("tenant-3", FreeIssuer);
        await Tenants.RetireAsync(
            new TenantRetirement { TenantId = "tenant-3", Issuer = FreeIssuer },
            CancellationToken.None
        );
        await ReserveInOtherCellAsync("tenant-4", "https://op.example/tenant-4");

        var page = await Tenants.ListCellTenantsOrDefaultAsync(
            CellName,
            null,
            10,
            CancellationToken.None
        );

        Assert.NotNull(page);
        Assert.Null(page.Continuation);
        Assert.Equal(2, page.Items.Count);
        var first = page.Items[0];
        Assert.Equal(TenantId, first.TenantId);
        Assert.Equal(CellTenantStates.Reserved, first.State);
        Assert.Equal(Issuer, first.Issuer);
        Assert.Null(first.TeamId);
        Assert.Empty(first.RetiredIssuers);
        var second = page.Items[1];
        Assert.Equal(OtherTenantId, second.TenantId);
        Assert.Equal(CellTenantStates.Placed, second.State);
        Assert.Equal(OtherIssuer, second.Issuer);
        Assert.Equal(TeamId, second.TeamId);
        Assert.Empty(second.RetiredIssuers);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheTenantsSpanPages_ListsEachOnceInIdentifierOrder()
    {
        await RegisterCellsAsync();
        var third = await ReserveAsync("tenant-3", FreeIssuer);
        Assert.True(third.IsReserved);
        var first = await ReserveAsync(TenantId, Issuer);
        Assert.True(first.IsReserved);
        var second = await ReserveAsync(OtherTenantId, OtherIssuer);
        Assert.True(second.IsReserved);

        var firstPage = await Tenants.ListCellTenantsOrDefaultAsync(
            CellName,
            null,
            2,
            CancellationToken.None
        );

        Assert.NotNull(firstPage);
        Assert.Equal([TenantId, OtherTenantId], firstPage.Items.Select(x => x.TenantId));
        Assert.Equal(OtherTenantId, firstPage.Continuation);

        var secondPage = await Tenants.ListCellTenantsOrDefaultAsync(
            CellName,
            firstPage.Continuation,
            2,
            CancellationToken.None
        );

        Assert.NotNull(secondPage);
        Assert.Equal(["tenant-3"], secondPage.Items.Select(x => x.TenantId));
        Assert.Null(secondPage.Continuation);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheTenantChangedItsIssuer_ListsTheIssuerItGaveUp()
    {
        await RegisterCellsAsync();
        await ReserveAndPlaceAsync(TenantId, Issuer);
        var change = await Tenants.ChangeIssuerAsync(
            new TenantIssuerChange
            {
                TenantId = TenantId,
                PreviousIssuer = Issuer,
                Issuer = FreeIssuer,
            },
            CancellationToken.None
        );
        Assert.True(change.IsReserved);

        var page = await Tenants.ListCellTenantsOrDefaultAsync(
            CellName,
            null,
            10,
            CancellationToken.None
        );

        Assert.NotNull(page);
        var item = Assert.Single(page.Items);
        Assert.Equal(FreeIssuer, item.Issuer);
        Assert.Equal([Issuer], item.RetiredIssuers);
    }

    #endregion
}
