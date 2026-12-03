// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NCode.Identity.OpenId.GlobalDirectory.Server.Entities;
using NCode.Identity.Secrets.Persistence;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class DirectoryCellTenantsEndpointsTests : IAsyncLifetime
{
    private const string ServerIssuer = "https://control-plane.example";
    private const string ControlPlaneCell = "control";
    private const string CellName = "a";
    private const string OtherCellName = "b";
    private const string TeamId = "team-1";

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
        builder.Configuration.AddInMemoryCollection(
            DirectoryServerTestOptions.Create(ControlPlaneCell, "root", ServerIssuer)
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

    private static string TenantsPath(string cell) => $"/directory/v1/cells/{cell}/tenants";

    private async ValueTask AddCellsAsync(CancellationToken cancellationToken = default)
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        foreach (var name in new[] { CellName, OtherCellName })
        {
            dbContext
                .Set<CellRecord>()
                .Add(
                    new CellRecord
                    {
                        Name = name,
                        Region = "us",
                        Kind = CellKinds.Shared,
                        ClientJwksJson = """{"keys":[]}""",
                    }
                );
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask AddTenantAsync(
        string tenantId,
        string cell,
        string state,
        string? teamId = null,
        string[]? retiredIssuers = null,
        CancellationToken cancellationToken = default
    )
    {
        var issuer = $"https://{tenantId}.example/";
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        dbContext
            .Set<TenantRecord>()
            .Add(
                new TenantRecord
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = tenantId,
                    NormalizedTenantId = tenantId,
                    Issuer = issuer,
                    NormalizedIssuer = issuer,
                    NormalizedTeamId = teamId,
                    Cell = cell,
                    State = state,
                }
            );
        foreach (var retiredIssuer in retiredIssuers ?? [])
        {
            dbContext
                .Set<RetiredIssuerRecord>()
                .Add(
                    new RetiredIssuerRecord
                    {
                        Id = Guid.CreateVersion7(),
                        Issuer = retiredIssuer,
                        NormalizedIssuer = retiredIssuer,
                        TenantId = tenantId,
                        NormalizedTenantId = tenantId,
                    }
                );
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask AddTenantsAsync(
        string cell,
        int count,
        CancellationToken cancellationToken = default
    )
    {
        var services = (App ?? throw new InvalidOperationException()).Services;
        var factory = services.GetRequiredService<IDbContextFactory<DirectoryDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(cancellationToken);
        for (var index = 0; index < count; index++)
        {
            var tenantId = $"tenant-{index:D4}";
            var issuer = $"https://{tenantId}.example/";
            dbContext
                .Set<TenantRecord>()
                .Add(
                    new TenantRecord
                    {
                        Id = Guid.CreateVersion7(),
                        TenantId = tenantId,
                        NormalizedTenantId = tenantId,
                        Issuer = issuer,
                        NormalizedIssuer = issuer,
                        Cell = cell,
                        State = TenantRecord.StatePlaced,
                    }
                );
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async ValueTask<DirectoryPage<CellTenant>> GetPageAsync(
        string path,
        CancellationToken cancellationToken = default
    )
    {
        var response = await Client.GetAsync(path, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await response.Content.ReadFromJsonAsync<DirectoryPage<CellTenant>>(
            WebOptions,
            cancellationToken
        );
        return Assert.IsType<DirectoryPage<CellTenant>>(page);
    }

    #region ListCellTenants Tests

    [Fact]
    public async Task ListCellTenants_FromTheControlPlane_ListsTheCellsReservedAndPlacedTenants()
    {
        await AddCellsAsync();
        await AddTenantAsync("reserved-one", CellName, TenantRecord.StateReserved);
        await AddTenantAsync(
            "placed-one",
            CellName,
            TenantRecord.StatePlaced,
            TeamId,
            ["https://old.example/"]
        );
        await AddTenantAsync("retired-one", CellName, TenantRecord.StateRetired);
        await AddTenantAsync("other-one", OtherCellName, TenantRecord.StatePlaced);
        await AuthenticateAsync(ControlPlaneCell);

        var page = await GetPageAsync(TenantsPath(CellName));

        Assert.Null(page.Continuation);
        Assert.Equal(2, page.Items.Count);
        var placed = page.Items[0];
        Assert.Equal("placed-one", placed.TenantId);
        Assert.Equal(CellTenantStates.Placed, placed.State);
        Assert.Equal("https://placed-one.example/", placed.Issuer);
        Assert.Equal(TeamId, placed.TeamId);
        Assert.Equal(["https://old.example/"], placed.RetiredIssuers);
        var reserved = page.Items[1];
        Assert.Equal("reserved-one", reserved.TenantId);
        Assert.Equal(CellTenantStates.Reserved, reserved.State);
        Assert.Empty(reserved.RetiredIssuers);
    }

    [Fact]
    public async Task ListCellTenants_WithALimit_PagesThroughTheContinuation()
    {
        await AddCellsAsync();
        await AddTenantAsync("tenant-a", CellName, TenantRecord.StatePlaced);
        await AddTenantAsync("tenant-b", CellName, TenantRecord.StatePlaced);
        await AddTenantAsync("tenant-c", CellName, TenantRecord.StatePlaced);
        await AuthenticateAsync(ControlPlaneCell);

        var path = $"{TenantsPath(CellName)}?limit=2";
        var first = await GetPageAsync(path);
        var second = await GetPageAsync(
            $"{path}&after={Uri.EscapeDataString(first.Continuation!)}"
        );

        Assert.Equal(["tenant-a", "tenant-b"], first.Items.Select(item => item.TenantId));
        Assert.NotNull(first.Continuation);
        var last = Assert.Single(second.Items);
        Assert.Equal("tenant-c", last.TenantId);
        Assert.Null(second.Continuation);
    }

    [Fact]
    public async Task ListCellTenants_WhenTheLimitIsBelowOne_ListsOneTenant()
    {
        await AddCellsAsync();
        await AddTenantAsync("tenant-a", CellName, TenantRecord.StatePlaced);
        await AddTenantAsync("tenant-b", CellName, TenantRecord.StatePlaced);
        await AuthenticateAsync(ControlPlaneCell);

        var page = await GetPageAsync($"{TenantsPath(CellName)}?limit=0");

        var item = Assert.Single(page.Items);
        Assert.Equal("tenant-a", item.TenantId);
        Assert.NotNull(page.Continuation);
    }

    [Fact]
    public async Task ListCellTenants_WhenTheLimitIsAboveTheMaximum_ListsTheMaximum()
    {
        await AddCellsAsync();
        await AddTenantsAsync(CellName, 1001);
        await AuthenticateAsync(ControlPlaneCell);

        var page = await GetPageAsync($"{TenantsPath(CellName)}?limit=1001");

        Assert.Equal(1000, page.Items.Count);
        Assert.NotNull(page.Continuation);
    }

    [Fact]
    public async Task ListCellTenants_WhenTheCellHoldsNoTenants_ListsAnEmptyLastPage()
    {
        await AddCellsAsync();
        await AuthenticateAsync(ControlPlaneCell);

        var page = await GetPageAsync(TenantsPath(CellName));

        Assert.Empty(page.Items);
        Assert.Null(page.Continuation);
    }

    [Fact]
    public async Task ListCellTenants_WhenTheCellIsUnknown_AnswersNotFound()
    {
        await AddCellsAsync();
        await AuthenticateAsync(ControlPlaneCell);

        var response = await Client.GetAsync(TenantsPath("unknown"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal("The directory holds no such cell.", detail);
    }

    [Fact]
    public async Task ListCellTenants_FromAnotherCell_AnswersForbidden()
    {
        await AddCellsAsync();
        await AuthenticateAsync(CellName);

        var response = await Client.GetAsync(TenantsPath(CellName));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListCellTenants_WithAnInvalidContinuation_AnswersBadRequest()
    {
        await AddCellsAsync();
        await AuthenticateAsync(ControlPlaneCell);

        var response = await Client.GetAsync($"{TenantsPath(CellName)}?after=Not_A_Tenant");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(WebOptions);
        var detail = problem.GetProperty("detail").GetString();
        Assert.Equal("The continuation is not valid.", detail);
    }

    #endregion
}
