// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NCode.Identity.Json;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.OpenId.GlobalDirectory.Server.Stores;
using NCode.Identity.Persistence;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class DefaultDirectoryStoreMoveTests : DefaultDirectoryStoreTestBase
{
    private const string TargetCellName = "cell-b";
    private const string OtherRegion = "region-b";

    private async ValueTask RegisterCellAsync(
        string name,
        string region,
        CancellationToken cancellationToken = default
    ) =>
        await ReportCellAsync(
            new CellDescriptor
            {
                Name = name,
                Region = region,
                Kind = CellKinds.Shared,
                ManagementUrl = $"https://{name}.example/",
            },
            cancellationToken
        );

    private async ValueTask OfferMoveAsync(
        string fromCell,
        string toCell,
        CancellationToken cancellationToken = default
    )
    {
        var result = await Tenants.OfferMoveAsync(TenantId, fromCell, toCell, cancellationToken);
        Assert.True(result.IsOffered);
    }

    private static TenantMoveOfferRecord CreateOfferRecord(
        string tenantId,
        DateTimeOffset expiresWhen
    ) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            NormalizedTenantId = tenantId.ToLowerInvariant(),
            TenantId = tenantId,
            FromCell = CellName,
            ToCell = TargetCellName,
            CreatedWhen = expiresWhen.AddHours(-1),
            ExpiresWhen = expiresWhen,
        };

    #region OfferMoveAsync Tests

    [Fact]
    public async Task OfferMoveAsync_ForPlacedTenant_RecordsOffer()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.True(result.IsOffered);
        var offer = await ReadMoveOfferAsync(TenantId);
        Assert.NotNull(offer);
        Assert.Equal(CellName, offer.FromCell);
        Assert.Equal(TargetCellName, offer.ToCell);
        Assert.Equal(TimeProvider.GetUtcNow(), offer.CreatedWhen);
        Assert.Equal(TimeProvider.GetUtcNow().AddHours(1), offer.ExpiresWhen);
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
    }

    [Fact]
    public async Task OfferMoveAsync_WhenOfferedAgain_KeepsASingleOfferForTheNewTarget()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await RegisterCellAsync("cell-c", CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);
        TimeProvider.Advance(TimeSpan.FromMinutes(5));

        await OfferMoveAsync(CellName, "cell-c");

        var offer = await ReadMoveOfferAsync(TenantId);
        Assert.NotNull(offer);
        Assert.Equal("cell-c", offer.ToCell);
        Assert.Equal(TimeProvider.GetUtcNow().AddHours(1), offer.ExpiresWhen);
    }

    [Fact]
    public async Task OfferMoveAsync_FromCellThatDoesNotHoldTenant_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await RegisterCellAsync("cell-c", CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            "cell-c",
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal(
            $"The tenant '{TenantId}' is not placed in the cell 'cell-c'.",
            result.ConflictDetail
        );
        Assert.Null(await ReadMoveOfferAsync(TenantId));
    }

    [Fact]
    public async Task OfferMoveAsync_WhenTheTenantIsOnlyReserved_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        Assert.True((await ReserveAsync(TenantId, Issuer)).IsReserved);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal($"The tenant '{TenantId}' is not placed in a cell.", result.ConflictDetail);
    }

    [Fact]
    public async Task OfferMoveAsync_WhenTheTargetIsTheSourceCell_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            CellName,
            CellName,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal(
            $"The tenant '{TenantId}' is already placed in the cell '{CellName}'.",
            result.ConflictDetail
        );
    }

    [Fact]
    public async Task OfferMoveAsync_WhenTheTargetCellIsNotRegistered_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal($"The cell '{TargetCellName}' is not registered.", result.ConflictDetail);
    }

    [Fact]
    public async Task OfferMoveAsync_WhenTheCellsAreInAnotherRegion_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, OtherRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal(
            $"The cells '{CellName}' and '{TargetCellName}' are in different regions, and a tenant moves only within its region.",
            result.ConflictDetail
        );
        Assert.Null(await ReadMoveOfferAsync(TenantId));
    }

    [Fact]
    public async Task OfferMoveAsync_WhenTheTenantIsTheControlPlaneTenant_ConflictsAndRecordsNoOffer()
    {
        await RegisterCellAsync(ControlPlaneCell, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            ControlPlaneTenantId,
            ControlPlaneCell,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal(
            $"The tenant '{ControlPlaneTenantId}' is the control-plane cell's root tenant, which DirectoryServer:ControlPlane:TenantId names, and it never leaves that cell.",
            result.ConflictDetail
        );
        Assert.Null(await ReadMoveOfferAsync(ControlPlaneTenantId));
        Assert.Equal(ControlPlaneCell, (await ReadTenantAsync(ControlPlaneTenantId))?.Cell);
    }

    [Fact]
    public async Task OfferMoveAsync_WhenTheTargetIsTheControlPlaneCell_ConflictsAndRecordsNoOffer()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(ControlPlaneCell, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.OfferMoveAsync(
            TenantId,
            CellName,
            ControlPlaneCell,
            CancellationToken.None
        );

        Assert.False(result.IsOffered);
        Assert.Equal(
            $"The cell '{ControlPlaneCell}' is the control-plane cell, which holds only the control-plane tenant, so it cannot hold the tenant '{TenantId}'.",
            result.ConflictDetail
        );
        Assert.Null(await ReadMoveOfferAsync(TenantId));
    }

    #endregion

    #region MoveAsync Tests

    [Fact]
    public async Task MoveAsync_WithOffer_MovesAndConsumesOffer()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);
        TimeProvider.Advance(TimeSpan.FromMinutes(5));

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.True(result.IsMoved);
        var record = await ReadTenantAsync(TenantId);
        Assert.NotNull(record);
        Assert.Equal(TenantRecord.StatePlaced, record.State);
        Assert.Equal(TargetCellName, record.Cell);
        Assert.Equal(TimeProvider.GetUtcNow(), record.ModifiedWhen);
        Assert.Null(await ReadMoveOfferAsync(TenantId));
        var placement = await Tenants.GetPlacementOrDefaultAsync(TenantId, CancellationToken.None);
        Assert.NotNull(placement);
        Assert.Equal(TargetCellName, placement.Cell);
        Assert.Equal(CellRegion, placement.Region);
        Assert.Equal(Issuer, placement.Issuer);
    }

    [Fact]
    public async Task MoveAsync_WhenTheMoveIsRetriedAfterItCommitted_IsMoved()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);
        var first = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        var second = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.True(first.IsMoved);
        Assert.True(second.IsMoved);
        Assert.Equal(TargetCellName, (await ReadTenantAsync(TenantId))?.Cell);
        Assert.Null(await ReadMoveOfferAsync(TenantId));
    }

    [Fact]
    public async Task MoveAsync_WithoutOffer_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The cell '{CellName}' has not offered the tenant '{TenantId}' to the cell '{TargetCellName}'.",
            result.ConflictDetail
        );
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
    }

    [Fact]
    public async Task MoveAsync_WithExpiredOffer_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);
        TimeProvider.Advance(TimeSpan.FromHours(1));

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The offer of the tenant '{TenantId}' to the cell '{TargetCellName}' has expired.",
            result.ConflictDetail
        );
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
    }

    [Fact]
    public async Task MoveAsync_WithOfferToOtherCell_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await RegisterCellAsync("cell-c", CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, "cell-c");

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The cell '{CellName}' has not offered the tenant '{TenantId}' to the cell '{TargetCellName}'.",
            result.ConflictDetail
        );
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
        Assert.NotNull(await ReadMoveOfferAsync(TenantId));
    }

    [Fact]
    public async Task MoveAsync_WhenPlacedInAnotherCell_ConflictsAndKeepsThePlacement()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await RegisterCellAsync("cell-c", CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(
            TenantId,
            "cell-c",
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The tenant '{TenantId}' is not placed in the cell 'cell-c'.",
            result.ConflictDetail
        );
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
    }

    [Fact]
    public async Task MoveAsync_WhenTheTenantIsOnlyReserved_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        Assert.True((await ReserveAsync(TenantId, Issuer)).IsReserved);

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal($"The tenant '{TenantId}' is not placed in a cell.", result.ConflictDetail);
        Assert.Equal(TenantRecord.StateReserved, (await ReadTenantAsync(TenantId))?.State);
    }

    [Fact]
    public async Task MoveAsync_WhenTheTenantIsUnknown_Conflicts()
    {
        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal($"The tenant '{TenantId}' is not placed in a cell.", result.ConflictDetail);
    }

    [Fact]
    public async Task MoveAsync_WhenTheCellsAreInAnotherRegion_ConflictsAndKeepsThePlacement()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, OtherRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The cells '{CellName}' and '{TargetCellName}' are in different regions, and a tenant moves only within its region.",
            result.ConflictDetail
        );
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
    }

    [Fact]
    public async Task MoveAsync_WhenTheTenantIsTheControlPlaneTenant_ConflictsAndKeepsThePlacement()
    {
        await RegisterCellAsync(ControlPlaneCell, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(
            ControlPlaneTenantId,
            ControlPlaneCell,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The tenant '{ControlPlaneTenantId}' is the control-plane cell's root tenant, which DirectoryServer:ControlPlane:TenantId names, and it never leaves that cell.",
            result.ConflictDetail
        );
        Assert.Equal(ControlPlaneCell, (await ReadTenantAsync(ControlPlaneTenantId))?.Cell);
    }

    [Fact]
    public async Task MoveAsync_WhenTheTargetCellIsNotRegistered_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal($"The cell '{TargetCellName}' is not registered.", result.ConflictDetail);
        Assert.Equal(CellName, (await ReadTenantAsync(TenantId))?.Cell);
    }

    [Fact]
    public async Task MoveAsync_WhenTheSourceCellIsNotRegistered_Conflicts()
    {
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal($"The cell '{CellName}' is not registered.", result.ConflictDetail);
    }

    [Fact]
    public async Task MoveAsync_WhenTheTargetIsTheSourceCell_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);

        var result = await Tenants.MoveAsync(TenantId, CellName, CellName, CancellationToken.None);

        Assert.False(result.IsMoved);
        Assert.Equal(
            $"The tenant '{TenantId}' is already placed in the cell '{CellName}'.",
            result.ConflictDetail
        );
    }

    [Fact]
    public async Task MoveAsync_WhenTheTenantIsRetired_Conflicts()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await Tenants.RetireAsync(
            new TenantRetirement { TenantId = TenantId, Issuer = Issuer },
            CancellationToken.None
        );

        var result = await Tenants.MoveAsync(
            TenantId,
            CellName,
            TargetCellName,
            CancellationToken.None
        );

        Assert.False(result.IsMoved);
        Assert.Equal(TenantRecord.StateRetired, (await ReadTenantAsync(TenantId))?.State);
    }

    #endregion

    #region RetireAsync Tests

    [Fact]
    public async Task RetireAsync_WhenTheTenantHasAMoveOffer_DeletesTheOffer()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);

        await Tenants.RetireAsync(
            new TenantRetirement { TenantId = TenantId, Issuer = Issuer },
            CancellationToken.None
        );

        var offer = await ReadMoveOfferAsync(TenantId);
        Assert.Null(offer);
    }

    #endregion

    #region RetireCellAsync Tests

    [Fact]
    public async Task RetireCellAsync_WhenATenantIsOfferedToTheCell_DeletesTheOffer()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);

        await CellRegistry.RetireAsync(TargetCellName, CancellationToken.None);

        var offer = await ReadMoveOfferAsync(TenantId);
        Assert.Null(offer);
    }

    [Fact]
    public async Task RetireCellAsync_WhenATenantIsOfferedToAnotherCell_KeepsTheOffer()
    {
        await RegisterCellAsync(CellName, CellRegion);
        await RegisterCellAsync(TargetCellName, CellRegion);
        await RegisterCellAsync("cell-c", CellRegion);
        await ReserveAndPlaceAsync(TenantId, Issuer);
        await OfferMoveAsync(CellName, TargetCellName);

        await CellRegistry.RetireAsync("cell-c", CancellationToken.None);

        var offer = await ReadMoveOfferAsync(TenantId);
        Assert.NotNull(offer);
        Assert.Equal(TargetCellName, offer.ToCell);
    }

    #endregion

    #region PruneExpiredAsync Tests

    [Fact]
    public async Task PruneExpiredAsync_WhenOffersExpired_DeletesThemAndKeepsTheUnexpired()
    {
        var now = TimeProvider.GetUtcNow();
        await AddMoveOfferRecordsAsync(
            [
                CreateOfferRecord("tenant-1", now.AddMinutes(-1)),
                CreateOfferRecord("tenant-2", now),
                CreateOfferRecord("tenant-3", now.AddMinutes(1)),
            ],
            CancellationToken.None
        );

        var removed = await MoveOfferPruner.PruneExpiredAsync(CancellationToken.None);

        Assert.Equal(2, removed);
        var first = await ReadMoveOfferAsync("tenant-1");
        Assert.Null(first);
        var second = await ReadMoveOfferAsync("tenant-2");
        Assert.Null(second);
        var third = await ReadMoveOfferAsync("tenant-3");
        Assert.NotNull(third);
    }

    [Fact]
    public async Task PruneExpiredAsync_WhenTheOffersSpanSeveralBatches_DeletesEveryExpiredOffer()
    {
        var now = TimeProvider.GetUtcNow();
        var expiredCount = DefaultDirectoryStore.MoveOfferPruneBatchSize + 1;
        var records = new List<TenantMoveOfferRecord>();
        for (var index = 0; index < expiredCount; index++)
        {
            records.Add(CreateOfferRecord($"tenant-{index:D3}", now.AddMinutes(-1)));
        }
        records.Add(CreateOfferRecord("tenant-999", now.AddMinutes(1)));
        await AddMoveOfferRecordsAsync(records, CancellationToken.None);

        var removed = await MoveOfferPruner.PruneExpiredAsync(CancellationToken.None);

        Assert.Equal(expiredCount, removed);
        var count = await CountMoveOffersAsync(CancellationToken.None);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task PruneExpiredAsync_WhenAFullBatchHoldsNoExpiredOffer_DeletesTheExpiredOfferThatFollows()
    {
        var now = TimeProvider.GetUtcNow();
        var records = new List<TenantMoveOfferRecord>();
        for (var index = 0; index < DefaultDirectoryStore.MoveOfferPruneBatchSize; index++)
        {
            records.Add(CreateOfferRecord($"tenant-{index:D3}", now.AddMinutes(1)));
        }
        records.Add(CreateOfferRecord("tenant-999", now.AddMinutes(-1)));
        await AddMoveOfferRecordsAsync(records, CancellationToken.None);

        var removed = await MoveOfferPruner.PruneExpiredAsync(CancellationToken.None);

        Assert.Equal(1, removed);
        var count = await CountMoveOffersAsync(CancellationToken.None);
        Assert.Equal(DefaultDirectoryStore.MoveOfferPruneBatchSize, count);
    }

    [Fact]
    public async Task PruneExpiredAsync_WhenAnotherDeleteRemovesAnOfferOfTheBatch_ContinuesWithTheNextBatch()
    {
        var now = TimeProvider.GetUtcNow();
        var timeProvider = new FakeTimeProvider(now);
        var interceptor = new DeleteFirstOfferInterceptor();
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddDbContextFactory<DirectoryDbContext>(options =>
            options.UseSqlite(connection).AddInterceptors(interceptor)
        );
        serviceCollection.AddPersistedPayloadSerializer();
        serviceCollection.AddSurrogateKeyGenerator();
        await using var provider = serviceCollection.BuildServiceProvider();
        var dbContextFactory = provider.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();

        var expiredCount = DefaultDirectoryStore.MoveOfferPruneBatchSize + 1;
        var records = new List<TenantMoveOfferRecord>();
        for (var index = 0; index < expiredCount; index++)
        {
            records.Add(CreateOfferRecord($"tenant-{index:D3}", now.AddMinutes(-1)));
        }
        await using (var dbContext = await dbContextFactory.CreateDbContextAsync())
        {
            await dbContext.Database.EnsureCreatedAsync();
            dbContext.TenantMoveOffers.AddRange(records);
            await dbContext.SaveChangesAsync();
        }

        // The interceptor deletes an offer of the first batch before that batch's own delete runs.
        interceptor.DbContextFactory = dbContextFactory;
        interceptor.IsArmed = true;
        var store = new DefaultDirectoryStore(
            dbContextFactory,
            Microsoft.Extensions.Options.Options.Create(new DirectoryServerOptions()),
            provider.GetRequiredService<IPersistedPayloadSerializer>(),
            provider.GetRequiredService<ISurrogateKeyGenerator>(),
            timeProvider
        );
        ITenantMoveOfferPruner pruner = store;

        var removed = await pruner.PruneExpiredAsync(CancellationToken.None);

        Assert.Equal(1, removed);
        await using var assertContext = await dbContextFactory.CreateDbContextAsync();
        var remaining = await assertContext.TenantMoveOffers.CountAsync();
        // The other delete runs in the batch's transaction on the shared connection, so it rolls back with the batch.
        Assert.Equal(DefaultDirectoryStore.MoveOfferPruneBatchSize, remaining);
    }

    [Fact]
    public async Task PruneExpiredAsync_WhenNoOfferExpired_DeletesNothing()
    {
        var now = TimeProvider.GetUtcNow();
        await AddMoveOfferRecordsAsync(
            [CreateOfferRecord("tenant-1", now.AddMinutes(1))],
            CancellationToken.None
        );

        var removed = await MoveOfferPruner.PruneExpiredAsync(CancellationToken.None);

        Assert.Equal(0, removed);
        var count = await CountMoveOffersAsync(CancellationToken.None);
        Assert.Equal(1, count);
    }

    #endregion

    private sealed class DeleteFirstOfferInterceptor : SaveChangesInterceptor
    {
        public IDbContextFactory<DirectoryDbContext>? DbContextFactory { get; set; }

        public bool IsArmed { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (!IsArmed)
            {
                return result;
            }

            IsArmed = false;
            Assert.NotNull(DbContextFactory);
            await using var otherContext = await DbContextFactory.CreateDbContextAsync(
                cancellationToken
            );
            var deleted = await otherContext
                .TenantMoveOffers.Where(x => x.NormalizedTenantId == "tenant-000")
                .ExecuteDeleteAsync(cancellationToken);
            Assert.Equal(1, deleted);
            return result;
        }
    }
}
