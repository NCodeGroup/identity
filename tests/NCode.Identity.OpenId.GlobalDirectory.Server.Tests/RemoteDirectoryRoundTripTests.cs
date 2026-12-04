// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.Secrets.Persistence;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

/// <summary>
/// Runs the remote adapters of the global directory against the directory server, hosted in-process on a
/// <see cref="TestServer"/> over in-memory Sqlite, so that the adapters and the server agree on the wire contract.
/// </summary>
public class RemoteDirectoryRoundTripTests : IAsyncLifetime
{
    private const string ServerIssuer = "https://control-plane.example";
    private const string Audience = GlobalDirectoryProtocol.DirectoryAudience;
    private const string CellName = "a";
    private const string OtherCellName = "b";
    private const string ThirdCellName = "c";
    private const string ControlPlaneTenantId = "root";
    private const string Region = "region-a";
    private const string TenantId = "tenant-1";
    private const string OtherTenantId = "tenant-2";
    private const string TenantIssuer = "https://op.example/tenant-1";
    private const string OtherTenantIssuer = "https://op.example/tenant-2";

    private MockRepository Mocks { get; } = new(MockBehavior.Strict);

    private string AccessToken { get; set; } = string.Empty;

    private SqliteConnection Connection { get; } = new("DataSource=:memory:");

    private WebApplication? App { get; set; }

    private ITenantDirectory? TenantsOrNull { get; set; }

    private ITeamDirectory? TeamsOrNull { get; set; }

    private IPlatformDirectory? PlatformOrNull { get; set; }

    private ICellDirectory? CellsOrNull { get; set; }

    private ITenantDirectory Tenants => TenantsOrNull ?? throw new InvalidOperationException();

    private ITeamDirectory Teams => TeamsOrNull ?? throw new InvalidOperationException();

    private IPlatformDirectory Platform => PlatformOrNull ?? throw new InvalidOperationException();

    private ICellDirectory Cells => CellsOrNull ?? throw new InvalidOperationException();

    public async Task InitializeAsync()
    {
        Connection.Open();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(
            DirectoryServerTestOptions.Create(CellName, ControlPlaneTenantId, ServerIssuer)
        );
        builder.Services.AddDbContextFactory<DirectoryDbContext>(options =>
            options.UseSqlite(Connection)
        );
        var libraries = DirectoryServerTestOptions.AddDirectoryTokenServices(builder.Services);
        builder.Services.AddSingleton<
            IPublicJwksReader,
            DirectoryServerTestOptions.AcceptingPublicJwksReader
        >();
        libraries.AddOpenIdDirectoryServer(builder.Configuration);

        var app = builder.Build();
        app.MapDirectory();

        var dbContextFactory = app.Services.GetRequiredService<
            IDbContextFactory<DirectoryDbContext>
        >();
        await using (var dbContext = await dbContextFactory.CreateDbContextAsync())
        {
            await dbContext.Database.EnsureCreatedAsync();
        }

        await app.StartAsync();
        App = app;
        await ActAsAsync(CellName);

        var handler = app.GetTestServer().CreateHandler();

        var factoryMock = Mocks.Create<IHttpClientFactory>();
        factoryMock
            .Setup(x => x.CreateClient(DirectoryClientDefaults.HttpClientName))
            .Returns(() => new HttpClient(handler, disposeHandler: false))
            .Verifiable(Times.AtLeastOnce);

        var tokenSourceMock = Mocks.Create<ICellTokenSource>();
        tokenSourceMock
            .Setup(x => x.GetAccessTokenAsync(It.IsAny<CancellationToken>()))
            .Returns(() => new ValueTask<string>(AccessToken))
            .Verifiable(Times.AtLeastOnce);

        var client = new DirectoryHttpClient(
            factoryMock.Object,
            tokenSourceMock.Object,
            Microsoft.Extensions.Options.Options.Create(
                new DirectoryClientOptions { Url = "http://localhost/" }
            )
        );

        TenantsOrNull = new RemoteTenantDirectory(client);
        TeamsOrNull = new RemoteTeamDirectory(client);
        PlatformOrNull = new RemotePlatformDirectory(client);
        CellsOrNull = new RemoteCellDirectory(client);
    }

    public async Task DisposeAsync()
    {
        if (App is not null)
            await App.DisposeAsync();

        await Connection.DisposeAsync();
        Mocks.Verify();
    }

    /// <summary>
    /// Makes the access token that the remote adapters send authenticate as the machine client of a cell.
    /// </summary>
    private async ValueTask ActAsAsync(
        string cellName,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        AccessToken = await DirectoryServerTestOptions.CreateTokenAsync(
            services,
            GlobalDirectoryProtocol.CellClientIdPrefix + cellName,
            cancellationToken: cancellationToken
        );
    }

    /// <summary>
    /// Stores the registration of the cell that a descriptor describes, as the control-plane cell's initializer or its
    /// registration route does, then has the cell report the descriptor through the remote adapter.
    /// </summary>
    private async ValueTask ReportCellAsync(
        CellDescriptor descriptor,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using (var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken))
        {
            // The initializer already wrote the control-plane cell's record; its region and kind are the descriptor's.
            var record = await dbContext.Cells.SingleOrDefaultAsync(
                entity => entity.Name == descriptor.Name,
                cancellationToken
            );
            if (record is null)
            {
                record = new CellRecord
                {
                    Name = descriptor.Name,
                    Region = descriptor.Region,
                    Kind = descriptor.Kind,
                    ClientJwksJson = """{"keys":[]}""",
                };
                dbContext.Cells.Add(record);
            }

            record.Region = descriptor.Region;
            record.Kind = descriptor.Kind;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await Cells.ReportAsync(descriptor, cancellationToken);
    }

    private static string SettingsWithLimit(int maxTenants) =>
        JsonSerializer.Serialize(new Dictionary<string, object> { ["max_tenants"] = maxTenants });

    private static TenantReservation CreateReservation(
        string tenantId,
        string? issuer,
        string cell = CellName,
        string? teamId = null
    ) =>
        new()
        {
            TenantId = tenantId,
            Issuer = issuer,
            Cell = cell,
            TeamId = teamId,
        };

    private static TeamDocument CreateTeam(
        string teamId,
        string? parentTeamId = null,
        string settingsJson = "{}"
    ) =>
        new()
        {
            TeamId = teamId,
            DisplayName = $"Team {teamId}",
            IsDisabled = false,
            ParentTeamId = parentTeamId,
            Settings = JsonElement.Parse(settingsJson),
            RootKeys = ImmutableDictionary<string, TeamRootKeyReference>.Empty.Add(
                "default",
                new TeamRootKeyReference("aws-kms", "key-reference")
                {
                    AccessIdentity = "access-identity",
                }
            ),
        };

    #region Tenant Tests

    [Fact]
    public async Task ReserveAsync_WhenTheIdentifierAndIssuerAreFree_ReservesTheTenant()
    {
        var result = await Tenants.ReserveAsync(
            CreateReservation(TenantId, TenantIssuer),
            CancellationToken.None
        );

        Assert.True(result.IsReserved);
        Assert.Null(result.ConflictDetail);
    }

    [Fact]
    public async Task ReserveAsync_WhenAnotherCellHoldsTheIdentifier_ConflictsWithTheHeldIdentifierText()
    {
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );

        await ActAsAsync(OtherCellName);
        var result = await Tenants.ReserveAsync(
            CreateReservation(TenantId, OtherTenantIssuer, OtherCellName),
            CancellationToken.None
        );

        Assert.False(result.IsReserved);
        Assert.Equal(
            $"Another tenant already has the identifier '{TenantId}'.",
            result.ConflictDetail
        );
    }

    [Fact]
    public async Task ReserveAsync_WhenAnotherCellHoldsTheIssuer_ConflictsWithTheHeldIssuerText()
    {
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );

        await ActAsAsync(OtherCellName);
        var result = await Tenants.ReserveAsync(
            CreateReservation(OtherTenantId, TenantIssuer, OtherCellName),
            CancellationToken.None
        );

        Assert.False(result.IsReserved);
        Assert.Equal(
            $"Another tenant already has the issuer '{TenantIssuer}'.",
            result.ConflictDetail
        );
    }

    [Fact]
    public async Task PlaceAsync_WhenTheTenantHasNoIssuer_AnswersAPlacementWithoutAnIssuer()
    {
        // The control-plane cell holds only its root tenant, so a workload cell holds this one.
        await ActAsAsync(OtherCellName);
        await ReportCellAsync(
            new CellDescriptor
            {
                Name = OtherCellName,
                Region = Region,
                Kind = CellKinds.Shared,
                ManagementUrl = "https://b.example/",
            },
            CancellationToken.None
        );
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, issuer: null, OtherCellName),
                    CancellationToken.None
                )
            ).IsReserved
        );

        var placeResult = await Tenants.PlaceAsync(
            new TenantPlacementRequest { TenantId = TenantId, Cell = OtherCellName },
            CancellationToken.None
        );

        Assert.True(placeResult.IsReserved);
        var placement = await Tenants.GetPlacementOrDefaultAsync(TenantId, CancellationToken.None);
        Assert.NotNull(placement);
        Assert.Equal(TenantId, placement.TenantId);
        Assert.Null(placement.Issuer);
        Assert.Equal(OtherCellName, placement.Cell);
        Assert.Equal(Region, placement.Region);
    }

    [Fact]
    public async Task PlaceAsync_WhenTheTenantIsReserved_AnswersThePlacement()
    {
        // The control-plane cell holds only its root tenant, so a workload cell holds this one.
        await ActAsAsync(OtherCellName);
        await ReportCellAsync(
            new CellDescriptor
            {
                Name = OtherCellName,
                Region = Region,
                Kind = CellKinds.Shared,
                ManagementUrl = "https://b.example/",
            },
            CancellationToken.None
        );
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer, OtherCellName),
                    CancellationToken.None
                )
            ).IsReserved
        );
        Assert.Null(await Tenants.GetPlacementOrDefaultAsync(TenantId, CancellationToken.None));

        var placeResult = await Tenants.PlaceAsync(
            new TenantPlacementRequest
            {
                TenantId = TenantId,
                Issuer = TenantIssuer,
                Cell = OtherCellName,
            },
            CancellationToken.None
        );

        Assert.True(placeResult.IsReserved);
        var placement = await Tenants.GetPlacementOrDefaultAsync(TenantId, CancellationToken.None);
        Assert.NotNull(placement);
        Assert.Equal(TenantId, placement.TenantId);
        Assert.Equal(TenantIssuer, placement.Issuer);
        Assert.Equal(OtherCellName, placement.Cell);
        Assert.Equal(Region, placement.Region);
    }

    [Fact]
    public async Task ReleaseAsync_WhenTheTenantIsReserved_FreesTheIdentifier()
    {
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );

        await Tenants.ReleaseAsync(TenantId, CancellationToken.None);

        await ActAsAsync(OtherCellName);
        var result = await Tenants.ReserveAsync(
            CreateReservation(TenantId, TenantIssuer, OtherCellName),
            CancellationToken.None
        );
        Assert.True(result.IsReserved);
    }

    [Fact]
    public async Task RetireAsync_WhenTheTenantIsRetired_RecordsTheIdentifierAndTheIssuer()
    {
        Assert.False(await Tenants.IsTenantIdRetiredAsync(TenantId, CancellationToken.None));
        Assert.Null(
            await Tenants.GetRetiredIssuerHolderOrDefaultAsync(TenantIssuer, CancellationToken.None)
        );
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );

        await Tenants.RetireAsync(
            new TenantRetirement { TenantId = TenantId, Issuer = TenantIssuer },
            CancellationToken.None
        );

        Assert.True(await Tenants.IsTenantIdRetiredAsync(TenantId, CancellationToken.None));
        Assert.Equal(
            TenantId,
            await Tenants.GetRetiredIssuerHolderOrDefaultAsync(TenantIssuer, CancellationToken.None)
        );
        Assert.Null(await Tenants.GetPlacementOrDefaultAsync(TenantId, CancellationToken.None));
    }

    [Fact]
    public async Task ReserveAsync_WhenTheIdentifierIsRetired_ConflictsWithTheDeletedTenantText()
    {
        await Tenants.RetireAsync(
            new TenantRetirement { TenantId = TenantId, Issuer = TenantIssuer },
            CancellationToken.None
        );

        var result = await Tenants.ReserveAsync(
            CreateReservation(TenantId, OtherTenantIssuer),
            CancellationToken.None
        );

        Assert.False(result.IsReserved);
        Assert.Equal(
            $"The tenant identifier '{TenantId}' belonged to a deleted tenant and is never reissued.",
            result.ConflictDetail
        );
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenTheNewIssuerIsFree_RetiresThePreviousIssuer()
    {
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );

        var result = await Tenants.ChangeIssuerAsync(
            new TenantIssuerChange
            {
                TenantId = TenantId,
                PreviousIssuer = TenantIssuer,
                Issuer = OtherTenantIssuer,
            },
            CancellationToken.None
        );

        Assert.True(result.IsReserved);
        Assert.Equal(
            TenantId,
            await Tenants.GetRetiredIssuerHolderOrDefaultAsync(TenantIssuer, CancellationToken.None)
        );
    }

    [Fact]
    public async Task ChangeIssuerAsync_WhenAnotherTenantHoldsTheIssuer_ConflictsWithTheHeldIssuerText()
    {
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(OtherTenantId, OtherTenantIssuer),
                    CancellationToken.None
                )
            ).IsReserved
        );

        var result = await Tenants.ChangeIssuerAsync(
            new TenantIssuerChange
            {
                TenantId = TenantId,
                PreviousIssuer = TenantIssuer,
                Issuer = OtherTenantIssuer,
            },
            CancellationToken.None
        );

        Assert.False(result.IsReserved);
        Assert.Equal(
            $"Another tenant already has the issuer '{OtherTenantIssuer}'.",
            result.ConflictDetail
        );
    }

    #endregion

    #region Cell Tenant Tests

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTenantsArePlacedInTwoCells_ListsOnlyTheNamedCellsTenants()
    {
        await ActAsAsync(OtherCellName);
        var otherCell = new CellDescriptor
        {
            Name = OtherCellName,
            Region = Region,
            Kind = CellKinds.Shared,
            ManagementUrl = "https://b.example/",
        };
        await ReportCellAsync(otherCell, CancellationToken.None);
        var otherReservation = CreateReservation(TenantId, TenantIssuer, OtherCellName);
        var otherReserved = await Tenants.ReserveAsync(otherReservation, CancellationToken.None);
        Assert.True(otherReserved.IsReserved);
        var otherPlacement = new TenantPlacementRequest
        {
            TenantId = TenantId,
            Issuer = TenantIssuer,
            Cell = OtherCellName,
        };
        var otherPlaced = await Tenants.PlaceAsync(otherPlacement, CancellationToken.None);
        Assert.True(otherPlaced.IsReserved);

        await ActAsAsync(ThirdCellName);
        var thirdCell = new CellDescriptor
        {
            Name = ThirdCellName,
            Region = Region,
            Kind = CellKinds.Shared,
            ManagementUrl = "https://c.example/",
        };
        await ReportCellAsync(thirdCell, CancellationToken.None);
        var thirdReservation = CreateReservation(OtherTenantId, OtherTenantIssuer, ThirdCellName);
        var thirdReserved = await Tenants.ReserveAsync(thirdReservation, CancellationToken.None);
        Assert.True(thirdReserved.IsReserved);
        var thirdPlacement = new TenantPlacementRequest
        {
            TenantId = OtherTenantId,
            Issuer = OtherTenantIssuer,
            Cell = ThirdCellName,
        };
        var thirdPlaced = await Tenants.PlaceAsync(thirdPlacement, CancellationToken.None);
        Assert.True(thirdPlaced.IsReserved);

        await ActAsAsync(CellName);
        var otherCellPage = await Tenants.ListCellTenantsOrDefaultAsync(
            OtherCellName,
            continuation: null,
            limit: 10,
            CancellationToken.None
        );
        var thirdCellPage = await Tenants.ListCellTenantsOrDefaultAsync(
            ThirdCellName,
            continuation: null,
            limit: 10,
            CancellationToken.None
        );

        Assert.NotNull(otherCellPage);
        var otherCellTenant = Assert.Single(otherCellPage.Items);
        Assert.Equal(TenantId, otherCellTenant.TenantId);
        Assert.Equal(TenantIssuer, otherCellTenant.Issuer);
        Assert.Equal(CellTenantStates.Placed, otherCellTenant.State);
        Assert.Empty(otherCellTenant.RetiredIssuers);
        Assert.Null(otherCellPage.Continuation);
        Assert.NotNull(thirdCellPage);
        var thirdCellTenant = Assert.Single(thirdCellPage.Items);
        Assert.Equal(OtherTenantId, thirdCellTenant.TenantId);
        Assert.Equal(OtherTenantIssuer, thirdCellTenant.Issuer);
        Assert.Equal(CellTenantStates.Placed, thirdCellTenant.State);
        Assert.Empty(thirdCellTenant.RetiredIssuers);
        Assert.Null(thirdCellPage.Continuation);
    }

    [Fact]
    public async Task ListCellTenantsOrDefaultAsync_WhenTheCellIsUnknown_ReturnsNull()
    {
        var page = await Tenants.ListCellTenantsOrDefaultAsync(
            "unknown",
            continuation: null,
            limit: 10,
            CancellationToken.None
        );

        Assert.Null(page);
    }

    #endregion

    #region Cell Feed Tests

    [Fact]
    public async Task GetFeedPositionOrDefaultAsync_WhenACellReadsTheFeed_ReportsTheSequenceItSent()
    {
        await ActAsAsync(OtherCellName);
        var otherCell = new CellDescriptor
        {
            Name = OtherCellName,
            Region = Region,
            Kind = CellKinds.Shared,
            ManagementUrl = "https://b.example/",
        };
        await ReportCellAsync(otherCell, CancellationToken.None);
        await Teams.ListChangesAsync(0, 10, CancellationToken.None);

        await ActAsAsync(CellName);
        var position = await Cells.GetFeedPositionOrDefaultAsync(
            OtherCellName,
            CancellationToken.None
        );

        Assert.NotNull(position);
        Assert.Equal(0, position.Sequence);
        Assert.NotNull(position.ReadWhen);
    }

    [Fact]
    public async Task GetFeedPositionOrDefaultAsync_WhenTheCellIsUnknown_ReturnsNull()
    {
        var position = await Cells.GetFeedPositionOrDefaultAsync("unknown", CancellationToken.None);

        Assert.Null(position);
    }

    #endregion

    #region Team And Platform Tests

    [Fact]
    public async Task PublishAsync_WhenATeamIsPublished_AnswersTheDocumentWithItsSequence()
    {
        Assert.Null(await Teams.GetOrDefaultAsync("team-1", CancellationToken.None));

        await Teams.PublishAsync(
            CreateTeam("team-1", settingsJson: SettingsWithLimit(3)),
            CancellationToken.None
        );

        var document = await Teams.GetOrDefaultAsync("team-1", CancellationToken.None);
        Assert.NotNull(document);
        Assert.Equal("team-1", document.TeamId);
        Assert.Equal("Team team-1", document.DisplayName);
        Assert.Null(document.ParentTeamId);
        Assert.Equal(SettingsWithLimit(3), document.Settings.GetRawText());
        var rootKey = document.RootKeys["default"];
        Assert.Equal("aws-kms", rootKey.KeyWrapperName);
        Assert.Equal("key-reference", rootKey.KeyReference);
        Assert.Equal("access-identity", rootKey.AccessIdentity);
        Assert.Equal(1, document.Sequence);
    }

    [Fact]
    public async Task RetireAsync_WhenATeamIsRetired_ReportsTheIdentifierAsRetired()
    {
        Assert.False(await Teams.IsTeamIdRetiredAsync("team-1", CancellationToken.None));
        await Teams.PublishAsync(CreateTeam("team-1"), CancellationToken.None);

        await Teams.RetireAsync("team-1", CancellationToken.None);

        Assert.True(await Teams.IsTeamIdRetiredAsync("team-1", CancellationToken.None));
        Assert.Null(await Teams.GetOrDefaultAsync("team-1", CancellationToken.None));
    }

    [Fact]
    public async Task ReserveAsync_WhenTheTeamIsPublished_Conflicts()
    {
        Assert.True((await Teams.ReserveAsync("team-1", CancellationToken.None)).IsReserved);
        await Teams.PublishAsync(
            new TeamDocument
            {
                TeamId = "team-1",
                DisplayName = "Team team-1",
                IsDisabled = false,
                Settings = JsonElement.Parse("{}"),
                RootKeys = ImmutableDictionary<string, TeamRootKeyReference>.Empty,
            },
            CancellationToken.None
        );

        var result = await Teams.ReserveAsync("team-1", CancellationToken.None);

        Assert.False(result.IsReserved);
        Assert.False(string.IsNullOrEmpty(result.ConflictDetail));
    }

    [Fact]
    public async Task PublishAsync_WhenThePlatformDocumentIsPublished_AnswersTheDocument()
    {
        Assert.Null(await Platform.GetOrDefaultAsync(CancellationToken.None));

        await Platform.PublishAsync(
            new PlatformDocument { Settings = JsonElement.Parse(SettingsWithLimit(5)) },
            CancellationToken.None
        );

        var document = await Platform.GetOrDefaultAsync(CancellationToken.None);
        Assert.NotNull(document);
        Assert.Equal(SettingsWithLimit(5), document.Settings.GetRawText());
        Assert.Equal(1, document.Sequence);
    }

    #endregion

    #region Limit Tests

    [Fact]
    public async Task ReserveAsync_WhenThePlatformIsAtItsLimit_ConflictsWithTheTeamLimitText()
    {
        await Platform.PublishAsync(
            new PlatformDocument { Settings = JsonElement.Parse(SettingsWithLimit(1)) },
            CancellationToken.None
        );
        await Teams.PublishAsync(CreateTeam("team-1"), CancellationToken.None);
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer, teamId: "team-1"),
                    CancellationToken.None
                )
            ).IsReserved
        );

        var result = await Tenants.ReserveAsync(
            CreateReservation(OtherTenantId, OtherTenantIssuer, teamId: "team-1"),
            CancellationToken.None
        );

        Assert.False(result.IsReserved);
        Assert.Equal("The team 'team-1' holds its maximum of 1 tenants.", result.ConflictDetail);
    }

    [Fact]
    public async Task ReserveAsync_WhenTheParentTeamIsAtItsLimit_ConflictsWithTheParentTeamText()
    {
        await Teams.PublishAsync(
            CreateTeam("parent", settingsJson: SettingsWithLimit(1)),
            CancellationToken.None
        );
        await Teams.PublishAsync(
            CreateTeam("child", parentTeamId: "parent"),
            CancellationToken.None
        );
        Assert.True(
            (
                await Tenants.ReserveAsync(
                    CreateReservation(TenantId, TenantIssuer, teamId: "child"),
                    CancellationToken.None
                )
            ).IsReserved
        );

        var result = await Tenants.ReserveAsync(
            CreateReservation(OtherTenantId, OtherTenantIssuer, teamId: "child"),
            CancellationToken.None
        );

        Assert.False(result.IsReserved);
        Assert.Equal("The team 'parent' holds its maximum of 1 tenants.", result.ConflictDetail);
    }

    #endregion

    #region Change Tests

    [Fact]
    public async Task ListChangesAsync_WithTeamAndPlatformChanges_PagesTheChangesByAfter()
    {
        await Teams.PublishAsync(CreateTeam("team-1"), CancellationToken.None);
        await Teams.PublishAsync(CreateTeam("team-2"), CancellationToken.None);
        await Platform.PublishAsync(
            new PlatformDocument { Settings = JsonElement.Parse(SettingsWithLimit(5)) },
            CancellationToken.None
        );
        await Teams.RetireAsync("team-2", CancellationToken.None);

        var firstPage = await Teams.ListChangesAsync(0, 2, CancellationToken.None);
        var secondPage = await Teams.ListChangesAsync(
            firstPage[^1].Sequence,
            10,
            CancellationToken.None
        );

        Assert.Equal(2, firstPage.Count);
        var teamChange = firstPage[0];
        Assert.Equal("team-1", teamChange.TeamId);
        Assert.NotNull(teamChange.Document);
        Assert.Equal("Team team-1", teamChange.Document.DisplayName);
        Assert.Null(teamChange.Platform);
        var platformChange = firstPage[1];
        Assert.Null(platformChange.TeamId);
        Assert.Null(platformChange.Document);
        Assert.NotNull(platformChange.Platform);
        Assert.Equal(SettingsWithLimit(5), platformChange.Platform.Settings.GetRawText());
        Assert.True(platformChange.Sequence > teamChange.Sequence);
        var retirement = Assert.Single(secondPage);
        Assert.Equal("team-2", retirement.TeamId);
        Assert.Null(retirement.Document);
        Assert.Null(retirement.Platform);
        Assert.True(retirement.Sequence > platformChange.Sequence);
    }

    #endregion

    #region Cell Tests

    [Fact]
    public async Task ReportAsync_WhenTheCallerIsTheCell_RegistersItAndListsIt()
    {
        var unreported = await Cells.GetOrDefaultAsync(CellName, CancellationToken.None);
        Assert.NotNull(unreported);
        Assert.Null(unreported.ManagementUrl);

        await ReportCellAsync(
            new CellDescriptor
            {
                Name = CellName,
                Region = Region,
                Kind = CellKinds.Dedicated,
                ManagementUrl = "https://a.example/",
            },
            CancellationToken.None
        );

        var cell = await Cells.GetOrDefaultAsync(CellName, CancellationToken.None);
        Assert.NotNull(cell);
        Assert.Equal(Region, cell.Region);
        Assert.Equal(CellKinds.Dedicated, cell.Kind);
        Assert.Equal("https://a.example/", cell.ManagementUrl);
        var listed = Assert.Single(
            await Cells.ListAsync(CancellationToken.None),
            candidate => candidate.Name == CellName
        );
        Assert.Equal("https://a.example/", listed.ManagementUrl);
    }

    #endregion
}
