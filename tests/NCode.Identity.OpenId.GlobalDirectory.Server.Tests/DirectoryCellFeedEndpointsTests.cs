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

public sealed class DirectoryCellFeedEndpointsTests : IAsyncLifetime
{
    private const string ServerIssuer = "https://control-plane.example";
    private const string ControlPlaneCell = "control";
    private const string CellName = "a";
    private const string OtherCellName = "b";
    private const string ChangesPath = "/directory/v1/teams/changes";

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
        var clientId = GlobalDirectoryProtocol.CellClientIdPrefix + cell;
        await AuthenticateClientAsync(clientId, cancellationToken);
    }

    private async ValueTask AuthenticateClientAsync(
        string clientId,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var token = await DirectoryServerTestOptions.CreateTokenAsync(
            services,
            clientId,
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

    private async ValueTask AddSequenceAsync(
        long lastSequence,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        var sequence = new DirectorySequenceRecord { LastSequence = lastSequence };
        dbContext.Set<DirectorySequenceRecord>().Add(sequence);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string FeedPath(string cell) => $"/directory/v1/cells/{cell}/feed";

    private async ValueTask<JsonElement> GetFeedAsync(
        string cell,
        CancellationToken cancellationToken = default
    )
    {
        var response = await Client.GetAsync(FeedPath(cell), cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions, cancellationToken);
    }

    #region GetCellFeed Tests

    [Fact]
    public async Task GetCellFeed_WhenTheCallerIsNotTheControlPlane_Returns403()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);

        var response = await Client.GetAsync(FeedPath(CellName));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal("Only the control-plane cell lists the directory's records.", detail);
    }

    [Fact]
    public async Task GetCellFeed_WhenTheCellIsUnknown_Returns404()
    {
        await AddCellsAsync();
        await AuthenticateAsync(ControlPlaneCell);

        var response = await Client.GetAsync(FeedPath("unknown"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal("The directory holds no such cell.", detail);
    }

    [Fact]
    public async Task GetCellFeed_WhenTheCellHasNotReadTheFeed_AnswersNullSequenceAndReadTimeAndTheNewestSequence()
    {
        await AddCellsAsync();
        await AddSequenceAsync(9);
        await AuthenticateAsync(ControlPlaneCell);

        var feed = await GetFeedAsync(CellName);

        Assert.Equal(JsonValueKind.Null, feed.GetProperty("sequence").ValueKind);
        Assert.Equal(JsonValueKind.Null, feed.GetProperty("readWhen").ValueKind);
        Assert.Equal(9, feed.GetProperty("latestSequence").GetInt64());
    }

    #endregion

    #region ListChanges Tests

    [Fact]
    public async Task ListChanges_WhenACellReadsAPage_RecordsTheSequenceItSentAndTheReadTime()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);
        var changes = await Client.GetAsync($"{ChangesPath}?after=7");
        Assert.Equal(HttpStatusCode.OK, changes.StatusCode);
        await AuthenticateAsync(ControlPlaneCell);

        var feed = await GetFeedAsync(CellName);
        var otherFeed = await GetFeedAsync(OtherCellName);

        Assert.Equal(7, feed.GetProperty("sequence").GetInt64());
        Assert.Equal(JsonValueKind.String, feed.GetProperty("readWhen").ValueKind);
        Assert.Equal(JsonValueKind.Null, otherFeed.GetProperty("sequence").ValueKind);
        Assert.Equal(JsonValueKind.Null, otherFeed.GetProperty("readWhen").ValueKind);
    }

    [Fact]
    public async Task ListChanges_WhenTheCallerIsNotACell_RecordsNoRead()
    {
        await AddCellsAsync();
        await AuthenticateClientAsync("operator");

        var changes = await Client.GetAsync($"{ChangesPath}?after=7");

        Assert.Equal(HttpStatusCode.OK, changes.StatusCode);
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync();
        var cells = await dbContext.Set<CellRecord>().AsNoTracking().ToListAsync();
        Assert.Contains(cells, cell => cell.Name == CellName);
        Assert.Contains(cells, cell => cell.Name == OtherCellName);
        Assert.All(cells, cell => Assert.Null(cell.FeedSequence));
        Assert.All(cells, cell => Assert.Null(cell.FeedReadWhen));
    }

    [Fact]
    public async Task ListChanges_WhenTheSequenceIsNegative_RecordsZero()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);
        var changes = await Client.GetAsync($"{ChangesPath}?after=-5");
        Assert.Equal(HttpStatusCode.OK, changes.StatusCode);
        await AuthenticateAsync(ControlPlaneCell);

        var feed = await GetFeedAsync(CellName);

        Assert.Equal(0, feed.GetProperty("sequence").GetInt64());
        Assert.Equal(JsonValueKind.String, feed.GetProperty("readWhen").ValueKind);
    }

    #endregion

    #region Route Metadata Tests

    [Fact]
    public void MapDirectory_CellFeedRoute_DeclaresForbiddenAndNotFound()
    {
        var app = App ?? throw new InvalidOperationException();
        var dataSource = app.Services.GetRequiredService<EndpointDataSource>();

        var routeEndpoints = dataSource.Endpoints.OfType<RouteEndpoint>();

        var endpoint = Assert.Single(
            routeEndpoints,
            candidate =>
                candidate.RoutePattern.RawText?.EndsWith(
                    "/cells/{name}/feed",
                    StringComparison.Ordinal
                ) == true
        );
        var statusCodes = endpoint
            .Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Select(metadata => metadata.StatusCode)
            .ToHashSet();

        Assert.Contains(StatusCodes.Status403Forbidden, statusCodes);
        Assert.Contains(StatusCodes.Status404NotFound, statusCodes);
    }

    #endregion
}
