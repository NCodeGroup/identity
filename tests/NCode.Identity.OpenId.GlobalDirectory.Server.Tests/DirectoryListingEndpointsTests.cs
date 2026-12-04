// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.Secrets.Persistence;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class DirectoryListingEndpointsTests : IAsyncLifetime
{
    private const string ServerIssuer = "https://control-plane.example";
    private const string ControlPlaneCell = "control";
    private const string CellName = "a";
    private const string OtherCellName = "b";
    private const string MoveOffersPath = "/directory/v1/tenant-move-offers";
    private const string RetiredTenantIdsPath = "/directory/v1/retired-tenant-ids";
    private const string RetiredTeamIdsPath = "/directory/v1/retired-team-ids";
    private const string ForbiddenDetail =
        "Only the control-plane cell lists the directory's records.";

    private static JsonSerializerOptions WebOptions { get; } = new(JsonSerializerDefaults.Web);

    private SqliteConnection Connection { get; } = new("DataSource=:memory:");

    private WebApplication? App { get; set; }

    private HttpClient? ClientOrNull { get; set; }

    private HttpClient Client => ClientOrNull ?? throw new InvalidOperationException();

    public async Task InitializeAsync()
    {
        Connection.Open();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var configuration = DirectoryServerTestOptions.Create(
            ControlPlaneCell,
            "root",
            ServerIssuer
        );
        builder.Configuration.AddInMemoryCollection(configuration);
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
        ClientOrNull = app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        ClientOrNull?.Dispose();
        if (App is not null)
            await App.DisposeAsync();

        await Connection.DisposeAsync();
    }

    private async ValueTask AuthenticateAsync(
        string cell,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var token = await DirectoryServerTestOptions.CreateTokenAsync(
            services,
            GlobalDirectoryProtocol.CellClientIdPrefix + cell,
            cancellationToken: cancellationToken
        );
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async ValueTask AddCellsAsync(CancellationToken cancellationToken = default)
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        foreach (var name in new[] { CellName, OtherCellName })
        {
            var cell = new CellRecord
            {
                Name = name,
                Region = "us",
                Kind = CellKinds.Shared,
                ClientJwksJson = """{"keys":[]}""",
            };
            dbContext.Set<CellRecord>().Add(cell);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask AddOfferAsync(
        string tenantId,
        TimeSpan expiresIn,
        CancellationToken cancellationToken = default
    )
    {
        var now = DateTimeOffset.UtcNow;
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        var offer = new TenantMoveOfferRecord
        {
            Id = Guid.CreateVersion7(),
            NormalizedTenantId = tenantId.ToLowerInvariant(),
            TenantId = tenantId,
            FromCell = CellName,
            ToCell = OtherCellName,
            CreatedWhen = now,
            ExpiresWhen = now + expiresIn,
        };
        dbContext.Set<TenantMoveOfferRecord>().Add(offer);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask AddOffersAsync(
        int count,
        TimeSpan expiresIn,
        CancellationToken cancellationToken = default
    )
    {
        var now = DateTimeOffset.UtcNow;
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        for (var index = 0; index < count; index++)
        {
            var tenantId = $"tenant-{index:D4}";
            var offer = new TenantMoveOfferRecord
            {
                Id = Guid.CreateVersion7(),
                NormalizedTenantId = tenantId,
                TenantId = tenantId,
                FromCell = CellName,
                ToCell = OtherCellName,
                CreatedWhen = now,
                ExpiresWhen = now + expiresIn,
            };
            dbContext.Set<TenantMoveOfferRecord>().Add(offer);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask AddRetiredTenantAsync(
        string tenantId,
        DateTimeOffset retiredWhen,
        string[]? retiredIssuers = null,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        var tenant = new TenantRecord
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            NormalizedTenantId = tenantId,
            State = TenantRecord.StateRetired,
            CreatedWhen = retiredWhen.AddDays(-1),
            ModifiedWhen = retiredWhen,
        };
        dbContext.Set<TenantRecord>().Add(tenant);
        foreach (var retiredIssuer in retiredIssuers ?? [])
        {
            var issuerRecord = new RetiredIssuerRecord
            {
                Id = Guid.CreateVersion7(),
                Issuer = retiredIssuer,
                NormalizedIssuer = retiredIssuer,
                TenantId = tenantId,
                NormalizedTenantId = tenantId,
            };
            dbContext.Set<RetiredIssuerRecord>().Add(issuerRecord);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask AddTeamAsync(
        string teamId,
        string state,
        DateTimeOffset? retiredWhen = null,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        var team = new TeamRecord
        {
            Id = Guid.CreateVersion7(),
            TeamId = teamId,
            NormalizedTeamId = teamId,
            NormalizedPath = $"/{teamId}/",
            State = state,
            RetiredWhen = retiredWhen,
        };
        dbContext.Set<TeamRecord>().Add(team);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask<DirectoryPage<T>> GetPageAsync<T>(
        string path,
        CancellationToken cancellationToken = default
    )
    {
        var response = await Client.GetAsync(path, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<DirectoryPage<T>>(
            WebOptions,
            cancellationToken
        );
        return Assert.IsType<DirectoryPage<T>>(page);
    }

    private async ValueTask<JsonElement> GetJsonAsync(
        string path,
        CancellationToken cancellationToken = default
    )
    {
        var response = await Client.GetAsync(path, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions, cancellationToken);
    }

    private async ValueTask AssertBadRequestAsync(
        string path,
        CancellationToken cancellationToken = default
    )
    {
        var response = await Client.GetAsync(path, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(
            WebOptions,
            cancellationToken
        );
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal("The continuation is not valid.", detail);
    }

    #region ListTenantMoveOffers Tests

    [Fact]
    public async Task ListTenantMoveOffers_FromTheControlPlane_ListsTheItems()
    {
        await AddCellsAsync();
        await AddOfferAsync("Tenant-One", TimeSpan.FromHours(1));
        await AddOfferAsync("tenant-expired", TimeSpan.FromHours(-1));
        await AuthenticateAsync(ControlPlaneCell);

        var json = await GetJsonAsync(MoveOffersPath);

        var items = json.GetProperty("items").EnumerateArray().ToList();
        var item = Assert.Single(items);
        var tenantId = item.GetProperty("tenantId").GetString();
        var fromCell = item.GetProperty("fromCell").GetString();
        var toCell = item.GetProperty("toCell").GetString();
        Assert.Equal("Tenant-One", tenantId);
        Assert.Equal(CellName, fromCell);
        Assert.Equal(OtherCellName, toCell);
        var createdWhen = item.GetProperty("createdWhen").GetDateTimeOffset();
        var expiresWhen = item.GetProperty("expiresWhen").GetDateTimeOffset();
        Assert.Equal(TimeSpan.FromHours(1), expiresWhen - createdWhen);
        var continuationKind = json.TryGetProperty("continuation", out var continuation)
            ? continuation.ValueKind
            : JsonValueKind.Null;
        Assert.Equal(JsonValueKind.Null, continuationKind);
    }

    [Fact]
    public async Task ListTenantMoveOffers_WithALimit_PagesThroughTheContinuation()
    {
        await AddCellsAsync();
        await AddOfferAsync("tenant-a", TimeSpan.FromHours(1));
        await AddOfferAsync("tenant-b", TimeSpan.FromHours(1));
        await AddOfferAsync("tenant-c", TimeSpan.FromHours(1));
        await AuthenticateAsync(ControlPlaneCell);

        var path = $"{MoveOffersPath}?limit=2";
        var first = await GetPageAsync<TenantMoveOffer>(path);
        Assert.NotNull(first.Continuation);
        var after = Uri.EscapeDataString(first.Continuation);
        var second = await GetPageAsync<TenantMoveOffer>($"{path}&after={after}");

        var firstTenantIds = first.Items.Select(item => item.TenantId);
        Assert.Equal(["tenant-a", "tenant-b"], firstTenantIds);
        var last = Assert.Single(second.Items);
        Assert.Equal("tenant-c", last.TenantId);
        Assert.Null(second.Continuation);
    }

    [Fact]
    public async Task ListTenantMoveOffers_WhenTheLimitIsBelowOne_ListsOneOffer()
    {
        await AddCellsAsync();
        await AddOfferAsync("tenant-a", TimeSpan.FromHours(1));
        await AddOfferAsync("tenant-b", TimeSpan.FromHours(1));
        await AuthenticateAsync(ControlPlaneCell);

        var page = await GetPageAsync<TenantMoveOffer>($"{MoveOffersPath}?limit=0");

        var item = Assert.Single(page.Items);
        Assert.Equal("tenant-a", item.TenantId);
        Assert.NotNull(page.Continuation);
    }

    [Fact]
    public async Task ListTenantMoveOffers_WhenTheLimitIsAboveTheMaximum_ListsTheMaximum()
    {
        await AddCellsAsync();
        await AddOffersAsync(1001, TimeSpan.FromHours(1));
        await AuthenticateAsync(ControlPlaneCell);

        var page = await GetPageAsync<TenantMoveOffer>($"{MoveOffersPath}?limit=1001");

        Assert.Equal(1000, page.Items.Count);
        Assert.NotNull(page.Continuation);
    }

    [Fact]
    public async Task ListTenantMoveOffers_FromAnotherCell_AnswersForbidden()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);

        var response = await Client.GetAsync(MoveOffersPath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal(ForbiddenDetail, detail);
    }

    [Fact]
    public async Task ListTenantMoveOffers_WithAnInvalidContinuation_AnswersBadRequest()
    {
        await AddCellsAsync();
        await AuthenticateAsync(ControlPlaneCell);

        await AssertBadRequestAsync($"{MoveOffersPath}?after=Not_A_Tenant");
    }

    #endregion

    #region ListRetiredTenantIds Tests

    [Fact]
    public async Task ListRetiredTenantIds_FromTheControlPlane_ListsTheItems()
    {
        var retiredWhen = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        await AddRetiredTenantAsync("tenant-one", retiredWhen, ["https://old.example/"]);
        await AddRetiredTenantAsync("tenant-two", retiredWhen);
        await AuthenticateAsync(ControlPlaneCell);

        var json = await GetJsonAsync(RetiredTenantIdsPath);

        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        var first = items[0];
        var firstTenantId = first.GetProperty("tenantId").GetString();
        var firstRetiredWhen = first.GetProperty("retiredWhen").GetDateTimeOffset();
        Assert.Equal("tenant-one", firstTenantId);
        Assert.Equal(retiredWhen, firstRetiredWhen);
        var issuers = first.GetProperty("retiredIssuers").EnumerateArray().ToList();
        var issuer = Assert.Single(issuers);
        Assert.Equal("https://old.example/", issuer.GetString());
        var second = items[1];
        var secondTenantId = second.GetProperty("tenantId").GetString();
        var secondIssuers = second.GetProperty("retiredIssuers").EnumerateArray().ToList();
        Assert.Equal("tenant-two", secondTenantId);
        Assert.Empty(secondIssuers);
    }

    [Fact]
    public async Task ListRetiredTenantIds_WithALimit_PagesThroughTheContinuation()
    {
        var retiredWhen = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        await AddRetiredTenantAsync("tenant-a", retiredWhen);
        await AddRetiredTenantAsync("tenant-b", retiredWhen);
        await AddRetiredTenantAsync("tenant-c", retiredWhen);
        await AuthenticateAsync(ControlPlaneCell);

        var path = $"{RetiredTenantIdsPath}?limit=2";
        var first = await GetPageAsync<RetiredTenantId>(path);
        Assert.NotNull(first.Continuation);
        var after = Uri.EscapeDataString(first.Continuation);
        var second = await GetPageAsync<RetiredTenantId>($"{path}&after={after}");

        var firstTenantIds = first.Items.Select(item => item.TenantId);
        Assert.Equal(["tenant-a", "tenant-b"], firstTenantIds);
        var last = Assert.Single(second.Items);
        Assert.Equal("tenant-c", last.TenantId);
        Assert.Null(second.Continuation);
    }

    [Fact]
    public async Task ListRetiredTenantIds_FromAnotherCell_AnswersForbidden()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);

        var response = await Client.GetAsync(RetiredTenantIdsPath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal(ForbiddenDetail, detail);
    }

    [Fact]
    public async Task ListRetiredTenantIds_WithAnInvalidContinuation_AnswersBadRequest()
    {
        await AuthenticateAsync(ControlPlaneCell);

        await AssertBadRequestAsync($"{RetiredTenantIdsPath}?after=Not_A_Tenant");
    }

    #endregion

    #region ListRetiredTeamIds Tests

    [Fact]
    public async Task ListRetiredTeamIds_FromTheControlPlane_ListsTheItems()
    {
        var retiredWhen = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        await AddTeamAsync("team-one", TeamRecord.StateRetired, retiredWhen);
        await AddTeamAsync("team-published", TeamRecord.StatePublished);
        await AuthenticateAsync(ControlPlaneCell);

        var json = await GetJsonAsync(RetiredTeamIdsPath);

        var items = json.GetProperty("items").EnumerateArray().ToList();
        var item = Assert.Single(items);
        var teamId = item.GetProperty("teamId").GetString();
        var itemRetiredWhen = item.GetProperty("retiredWhen").GetDateTimeOffset();
        Assert.Equal("team-one", teamId);
        Assert.Equal(retiredWhen, itemRetiredWhen);
    }

    [Fact]
    public async Task ListRetiredTeamIds_WithALimit_PagesThroughTheContinuation()
    {
        var retiredWhen = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        await AddTeamAsync("team-a", TeamRecord.StateRetired, retiredWhen);
        await AddTeamAsync("team-b", TeamRecord.StateRetired, retiredWhen);
        await AddTeamAsync("team-c", TeamRecord.StateRetired, retiredWhen);
        await AuthenticateAsync(ControlPlaneCell);

        var path = $"{RetiredTeamIdsPath}?limit=2";
        var first = await GetPageAsync<RetiredTeamId>(path);
        Assert.NotNull(first.Continuation);
        var after = Uri.EscapeDataString(first.Continuation);
        var second = await GetPageAsync<RetiredTeamId>($"{path}&after={after}");

        var firstTeamIds = first.Items.Select(item => item.TeamId);
        Assert.Equal(["team-a", "team-b"], firstTeamIds);
        var last = Assert.Single(second.Items);
        Assert.Equal("team-c", last.TeamId);
        Assert.Null(second.Continuation);
    }

    [Fact]
    public async Task ListRetiredTeamIds_FromAnotherCell_AnswersForbidden()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);

        var response = await Client.GetAsync(RetiredTeamIdsPath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal(ForbiddenDetail, detail);
    }

    [Fact]
    public async Task ListRetiredTeamIds_WithAnInvalidContinuation_AnswersBadRequest()
    {
        await AuthenticateAsync(ControlPlaneCell);

        await AssertBadRequestAsync($"{RetiredTeamIdsPath}?after=Not_A_Tenant");
    }

    #endregion

    #region Route Metadata Tests

    [Theory]
    [InlineData("/tenant-move-offers")]
    [InlineData("/retired-tenant-ids")]
    [InlineData("/retired-team-ids")]
    public void MapDirectory_ListingRoute_DeclaresBadRequestAndForbidden(string suffix)
    {
        var app = App ?? throw new InvalidOperationException();
        var dataSource = app.Services.GetRequiredService<EndpointDataSource>();

        var routeEndpoints = dataSource.Endpoints.OfType<RouteEndpoint>();

        var endpoint = Assert.Single(
            routeEndpoints,
            candidate =>
                candidate.RoutePattern.RawText?.EndsWith(suffix, StringComparison.Ordinal) == true
        );
        var statusCodes = endpoint
            .Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Select(metadata => metadata.StatusCode)
            .ToHashSet();

        Assert.Contains(StatusCodes.Status400BadRequest, statusCodes);
        Assert.Contains(StatusCodes.Status403Forbidden, statusCodes);
    }

    #endregion
}
