// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Platform;

/// <summary>
/// Proves that the control-plane cell lists what only the global directory knows: the tenant move offers, the retired
/// tenant identifiers with their issuers, and the retired team identifiers.
/// </summary>
public class DirectoryListingsTests
{
    private const string RetiredTenantId = "retired-tenant";
    private const string RetiredIssuer = "https://retired.platform.test";
    private const string RetiredTeamId = "retired-team";

    private static CancellationTokenSource CreateTimeout() => new(TimeSpan.FromMinutes(3));

    #region Scaffolding

    private static async ValueTask<PlatformHarness.ManagementCaller> StartReplicatedPlatformAsync(
        PlatformHarness platform,
        CancellationToken cancellationToken
    )
    {
        var administrator = await platform.CreateAdministratorAsync(cancellationToken);
        await platform.WaitForReplicaAsync(
            PlatformHarness.CellAName,
            administrator,
            cancellationToken
        );
        await platform.WaitForReplicaAsync(
            PlatformHarness.CellBName,
            administrator,
            cancellationToken
        );
        return administrator;
    }

    private static async ValueTask<List<JsonElement>> ListItemsAsync(
        PlatformHarness.ManagementCaller administrator,
        string route,
        CancellationToken cancellationToken
    )
    {
        var response = await administrator.GetAsync(
            $"{PlatformHarness.ControlPlaneUrl}/api/directory/{route}",
            cancellationToken
        );
        Assert.True(response.Status == HttpStatusCode.OK, response.Body);
        var page = JsonElement.Parse(response.Body);
        return page.GetProperty("items").EnumerateArray().ToList();
    }

    #endregion

    #region ListDirectory Tests

    [Fact]
    public async Task ListDirectory_WhenAMoveIsOfferedAndATenantAndATeamAreRetired_ListsEach()
    {
        using var timeout = CreateTimeout();
        await using var platform = await PlatformHarness.StartAsync(timeout.Token);
        var administrator = await StartReplicatedPlatformAsync(platform, timeout.Token);

        var cellATenantDirectory = platform.CellA.Services.GetRequiredService<ITenantDirectory>();
        var offerResult = await cellATenantDirectory.OfferMoveAsync(
            PlatformHarness.CellATenantId,
            PlatformHarness.CellAName,
            PlatformHarness.CellBName,
            timeout.Token
        );
        Assert.True(offerResult.IsOffered, offerResult.ConflictDetail);

        var controlPlaneTenantDirectory =
            platform.ControlPlane.Services.GetRequiredService<ITenantDirectory>();
        var retirement = new TenantRetirement
        {
            TenantId = RetiredTenantId,
            Issuer = RetiredIssuer,
        };
        await controlPlaneTenantDirectory.RetireAsync(retirement, timeout.Token);

        var controlPlaneTeamDirectory =
            platform.ControlPlane.Services.GetRequiredService<ITeamDirectory>();
        await controlPlaneTeamDirectory.RetireAsync(RetiredTeamId, timeout.Token);

        var offers = await ListItemsAsync(administrator, "tenant-move-offers", timeout.Token);
        var offer = Assert.Single(offers);
        var offerTenantId = offer.GetProperty("tenantId").GetString();
        var offerFromCell = offer.GetProperty("fromCell").GetString();
        var offerToCell = offer.GetProperty("toCell").GetString();
        Assert.Equal(PlatformHarness.CellATenantId, offerTenantId);
        Assert.Equal(PlatformHarness.CellAName, offerFromCell);
        Assert.Equal(PlatformHarness.CellBName, offerToCell);

        var retiredTenants = await ListItemsAsync(
            administrator,
            "retired-tenant-ids",
            timeout.Token
        );
        var retiredTenant = Assert.Single(
            retiredTenants,
            item => item.GetProperty("tenantId").GetString() == RetiredTenantId
        );
        var retiredIssuers = retiredTenant
            .GetProperty("retiredIssuers")
            .EnumerateArray()
            .Select(issuer => issuer.GetString())
            .ToList();
        var retiredIssuer = Assert.Single(retiredIssuers);
        Assert.Equal(RetiredIssuer, retiredIssuer);

        var retiredTeams = await ListItemsAsync(administrator, "retired-team-ids", timeout.Token);
        Assert.Single(
            retiredTeams,
            item => item.GetProperty("teamId").GetString() == RetiredTeamId
        );
    }

    #endregion
}
