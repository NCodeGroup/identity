// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NCode.Identity.Json;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.OpenId.GlobalDirectory.Server.Stores;
using NCode.Identity.Persistence;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

/// <summary>
/// Provides a <see cref="DefaultDirectoryStore"/> over an in-memory Sqlite database, and the helpers that the store's
/// tests share.
/// </summary>
public abstract class DefaultDirectoryStoreTestBase : IAsyncLifetime, IDisposable
{
    protected const string CellName = "cell-a";
    protected const string CellRegion = "region-a";
    protected const string TenantId = "tenant-1";
    protected const string OtherTenantId = "tenant-2";
    protected const string Issuer = "https://op.example/tenant-1";
    protected const string OtherIssuer = "https://op.example/tenant-2";
    protected const string FreeIssuer = "https://op.example/tenant-3";
    protected const string ControlPlaneCell = "control";
    protected const string ControlPlaneTenantId = "root";
    protected const string ControlPlaneIssuer = "https://op.example/root";

    private static Microsoft.Extensions.Options.IOptions<DirectoryServerOptions> CreateOptions() =>
        Microsoft.Extensions.Options.Options.Create(
            new DirectoryServerOptions
            {
                Issuer = "https://directory.example",
                ControlPlane = new DirectoryControlPlaneOptions
                {
                    Cell = ControlPlaneCell,
                    Region = CellRegion,
                    Kind = CellKinds.Shared,
                    TenantId = ControlPlaneTenantId,
                    Issuer = ControlPlaneIssuer,
                    ClientJwks = """{"keys":[]}""",
                },
            }
        );

    private SqliteConnection Connection { get; }
    private ServiceProvider Provider { get; }
    private IDbContextFactory<DirectoryDbContext> DbContextFactory { get; }
    private DefaultDirectoryStore Store { get; }

    protected FakeTimeProvider TimeProvider { get; } =
        new(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

    protected DefaultDirectoryStoreTestBase()
    {
        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddDbContextFactory<DirectoryDbContext>(options =>
            options.UseSqlite(Connection)
        );
        serviceCollection.AddPersistedPayloadSerializer();
        serviceCollection.AddSurrogateKeyGenerator();
        Provider = serviceCollection.BuildServiceProvider();
        DbContextFactory = Provider.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();

        using (var dbContext = DbContextFactory.CreateDbContext())
        {
            dbContext.Database.EnsureCreated();
        }

        Store = new DefaultDirectoryStore(
            DbContextFactory,
            CreateOptions(),
            Provider.GetRequiredService<IPersistedPayloadSerializer>(),
            Provider.GetRequiredService<ISurrogateKeyGenerator>(),
            TimeProvider
        );
    }

    /// <summary>
    /// Writes the platform's trust anchor, the control-plane cell and its root tenant, as the directory does when it
    /// starts, before each test runs.
    /// </summary>
    public virtual async Task InitializeAsync()
    {
        var initializer = new DirectoryAnchorInitializer(
            DbContextFactory,
            CreateOptions(),
            Provider.GetRequiredService<ISurrogateKeyGenerator>(),
            TimeProvider,
            new DirectoryAnchorState()
        );
        await initializer.StartAsync(CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task DisposeAsync() => await DisposeAsyncCore();

    /// <summary>
    /// Releases what a derived test class holds that needs an asynchronous disposal.
    /// </summary>
    /// <returns>A <see cref="ValueTask"/> that completes when the resources are released.</returns>
    protected virtual ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

    protected ITenantDirectory Tenants => Store;

    internal IDirectoryTenantWriter TenantWriter => Store;

    internal ITenantMoveOfferPruner MoveOfferPruner => Store;

    protected ITeamDirectory Teams => Store;

    internal IDirectoryTeamWriter TeamWriter => Store;

    protected ICellDirectory Cells => Store;

    internal ICellDirectory CellRegistry => Store;

    internal ICellClientKeyStore CellClientKeys => Store;

    /// <summary>
    /// Registers a cell with an empty key set and has it report its descriptor, as a cell of the platform does.
    /// </summary>
    protected async ValueTask ReportCellAsync(
        CellDescriptor descriptor,
        CancellationToken cancellationToken = default
    )
    {
        if (descriptor.Name == ControlPlaneCell)
        {
            // The directory holds the control-plane cell's registration from its configuration.
            await Cells.ReportAsync(descriptor, cancellationToken);
            return;
        }

        var registration = new CellRegistration
        {
            Name = descriptor.Name,
            Region = descriptor.Region,
            Kind = descriptor.Kind,
            Jwks = JsonElement.Parse("""{"keys":[]}"""),
        };
        await CellRegistry.RegisterAsync(registration, cancellationToken);
        await Cells.ReportAsync(descriptor, cancellationToken);
    }

    /// <summary>
    /// Writes a change row as given, bypassing the store, to seed a row the store never writes.
    /// </summary>
    protected async ValueTask AddChangeRecordAsync(
        DirectoryChangeRecord record,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.Changes.Add(record);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Writes tenant move offer rows as given, bypassing the store, to seed offers with any expiry.
    /// </summary>
    protected async ValueTask AddMoveOfferRecordsAsync(
        IReadOnlyCollection<TenantMoveOfferRecord> records,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.TenantMoveOffers.AddRange(records);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Writes the position of a cell's last read of the change feed onto the cell's record, bypassing the store, as the
    /// directory's feed route records it.
    /// </summary>
    protected async ValueTask SetCellFeedReadAsync(
        string name,
        long sequence,
        DateTimeOffset readWhen,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var cell = await dbContext.Cells.SingleAsync(
            entity => entity.Name == name,
            cancellationToken
        );
        cell.FeedSequence = sequence;
        cell.FeedReadWhen = readWhen;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    protected IPlatformDirectory Platform => Store;

    protected IReplicatedDocumentDirectory Replicated => Store;

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
            return;
        Provider.Dispose();
        Connection.Dispose();
    }

    protected static string SettingsWithLimit(int? maxTenants) =>
        maxTenants is { } limit
            ? JsonSerializer.Serialize(new Dictionary<string, object> { ["max_tenants"] = limit })
            : "{}";

    protected ValueTask<ReservationResult> ReserveAsync(
        string tenantId,
        string? issuer,
        string? teamId = null,
        CancellationToken cancellationToken = default
    ) =>
        Tenants.ReserveAsync(
            new TenantReservation
            {
                TenantId = tenantId,
                Issuer = issuer,
                TeamId = teamId,
                Cell = CellName,
            },
            cancellationToken
        );

    protected async ValueTask ReserveAndPlaceAsync(
        string tenantId,
        string? issuer,
        string? teamId = null,
        CancellationToken cancellationToken = default
    )
    {
        var result = await ReserveAsync(tenantId, issuer, teamId, cancellationToken);
        Assert.True(result.IsReserved);

        var placementResult = await Tenants.PlaceAsync(
            new TenantPlacementRequest
            {
                TenantId = tenantId,
                Issuer = issuer,
                Cell = CellName,
            },
            cancellationToken
        );
        Assert.True(placementResult.IsReserved);
    }

    protected ValueTask PublishTeamAsync(
        string teamId,
        string? parentTeamId = null,
        int? maxTenants = null,
        CancellationToken cancellationToken = default
    ) =>
        Teams.PublishAsync(
            new TeamDocument
            {
                TeamId = teamId,
                DisplayName = teamId,
                IsDisabled = false,
                ParentTeamId = parentTeamId,
                Settings = JsonElement.Parse(SettingsWithLimit(maxTenants)),
                RootKeys = ImmutableDictionary<string, TeamRootKeyReference>.Empty,
            },
            cancellationToken
        );

    protected ValueTask PublishPlatformAsync(
        int? maxTenants,
        CancellationToken cancellationToken = default
    ) =>
        Platform.PublishAsync(
            new PlatformDocument { Settings = JsonElement.Parse(SettingsWithLimit(maxTenants)) },
            cancellationToken
        );

    protected async ValueTask<TenantRecord?> ReadTenantAsync(
        string tenantId,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedTenantId = tenantId.ToLowerInvariant();
        return await dbContext
            .Tenants.AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.NormalizedTenantId == normalizedTenantId,
                cancellationToken
            );
    }

    protected async ValueTask<TenantMoveOfferRecord?> ReadMoveOfferAsync(
        string tenantId,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedTenantId = tenantId.ToLowerInvariant();
        return await dbContext
            .TenantMoveOffers.AsNoTracking()
            .SingleOrDefaultAsync(
                entity => entity.NormalizedTenantId == normalizedTenantId,
                cancellationToken
            );
    }

    protected async ValueTask<int> CountMoveOffersAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.TenantMoveOffers.CountAsync(cancellationToken);
    }

    protected async ValueTask<string?> ReadTeamPathAsync(
        string teamId,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedTeamId = teamId.ToLowerInvariant();
        return await dbContext
            .Teams.AsNoTracking()
            .Where(entity => entity.NormalizedTeamId == normalizedTeamId)
            .Select(entity => entity.NormalizedPath)
            .SingleOrDefaultAsync(cancellationToken);
    }

    protected async ValueTask<int> CountPlatformRowsAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Platforms.CountAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the text that the team row of a team stores as its document, or <c>null</c> when it stores none.
    /// </summary>
    protected async ValueTask<string?> ReadTeamDocumentJsonAsync(
        string teamId,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedTeamId = teamId.ToLowerInvariant();
        return await dbContext
            .Teams.AsNoTracking()
            .Where(entity => entity.NormalizedTeamId == normalizedTeamId)
            .Select(entity => entity.DocumentJson)
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the text that the platform row stores as its document, or <c>null</c> when no platform row exists.
    /// </summary>
    protected async ValueTask<string?> ReadPlatformDocumentJsonAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext
            .Platforms.AsNoTracking()
            .Select(entity => entity.DocumentJson)
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the text that the change with a sequence number stores as its document, or <c>null</c> when it stores
    /// none.
    /// </summary>
    protected async ValueTask<string?> ReadChangeDocumentJsonAsync(
        long sequence,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext
            .Changes.AsNoTracking()
            .Where(entity => entity.Sequence == sequence)
            .Select(entity => entity.DocumentJson)
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Writes a text of the test's own into the document column of a team's row, past the store.
    /// </summary>
    protected async ValueTask ReplaceTeamDocumentJsonAsync(
        string teamId,
        string documentJson,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalizedTeamId = teamId.ToLowerInvariant();
        var team = await dbContext.Teams.SingleAsync(
            entity => entity.NormalizedTeamId == normalizedTeamId,
            cancellationToken
        );
        team.DocumentJson = documentJson;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Writes a text of the test's own into the document column of the platform row, past the store.
    /// </summary>
    protected async ValueTask ReplacePlatformDocumentJsonAsync(
        string documentJson,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var platform = await dbContext.Platforms.SingleAsync(cancellationToken);
        platform.DocumentJson = documentJson;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Writes a text of the test's own into the document column of the change with a sequence number, past the store.
    /// </summary>
    protected async ValueTask ReplaceChangeDocumentJsonAsync(
        long sequence,
        string documentJson,
        CancellationToken cancellationToken = default
    )
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        var change = await dbContext.Changes.SingleAsync(
            entity => entity.Sequence == sequence,
            cancellationToken
        );
        change.DocumentJson = documentJson;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
