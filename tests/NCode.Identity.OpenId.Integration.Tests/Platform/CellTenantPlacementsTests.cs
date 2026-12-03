// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Platform;

/// <summary>
/// Proves that the control-plane cell lists the tenants the directory places in each cell, whether or not the cell
/// answers.
/// </summary>
public class CellTenantPlacementsTests
{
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

    private static async ValueTask<List<string?>> ListCellTenantIdsAsync(
        PlatformHarness.ManagementCaller administrator,
        string cellName,
        CancellationToken cancellationToken
    )
    {
        var tenants = await administrator.GetAsync(
            $"{PlatformHarness.ControlPlaneUrl}/api/cells/{cellName}/tenants",
            cancellationToken
        );
        Assert.True(tenants.Status == HttpStatusCode.OK, tenants.Body);
        var page = JsonElement.Parse(tenants.Body);
        return page.GetProperty("items")
            .EnumerateArray()
            .Select(tenant => tenant.GetProperty("tenantId").GetString())
            .ToList();
    }

    private static async ValueTask<string?> GetStateAsync(
        PlatformHarness.ManagementCaller administrator,
        string cellName,
        string tenantId,
        CancellationToken cancellationToken
    )
    {
        var tenants = await administrator.GetAsync(
            $"{PlatformHarness.ControlPlaneUrl}/api/cells/{cellName}/tenants",
            cancellationToken
        );
        Assert.True(tenants.Status == HttpStatusCode.OK, tenants.Body);
        var page = JsonElement.Parse(tenants.Body);
        return page.GetProperty("items")
            .EnumerateArray()
            .Single(tenant => tenant.GetProperty("tenantId").GetString() == tenantId)
            .GetProperty("state")
            .GetString();
    }

    #endregion

    #region ListCellTenants Tests

    [Fact]
    public async Task ListCellTenants_WhenTenantsArePlacedInTwoCells_ListsOnlyTheNamedCellsTenants()
    {
        using var timeout = CreateTimeout();
        await using var platform = await PlatformHarness.StartAsync(timeout.Token);
        var administrator = await StartReplicatedPlatformAsync(platform, timeout.Token);

        var cellATenantIds = await ListCellTenantIdsAsync(
            administrator,
            PlatformHarness.CellAName,
            timeout.Token
        );
        Assert.Contains(PlatformHarness.CellATenantId, cellATenantIds);
        Assert.DoesNotContain(PlatformHarness.CellBTenantId, cellATenantIds);
        var cellAState = await GetStateAsync(
            administrator,
            PlatformHarness.CellAName,
            PlatformHarness.CellATenantId,
            timeout.Token
        );
        Assert.Equal(CellTenantStates.Placed, cellAState);

        platform.Router.Stop(PlatformHarness.CellBName);

        var cellBTenantIds = await ListCellTenantIdsAsync(
            administrator,
            PlatformHarness.CellBName,
            timeout.Token
        );
        Assert.Contains(PlatformHarness.CellBTenantId, cellBTenantIds);
        Assert.DoesNotContain(PlatformHarness.CellATenantId, cellBTenantIds);
        var cellBState = await GetStateAsync(
            administrator,
            PlatformHarness.CellBName,
            PlatformHarness.CellBTenantId,
            timeout.Token
        );
        Assert.Equal(CellTenantStates.Placed, cellBState);

        platform.Router.Start(PlatformHarness.CellBName);

        var missing = await administrator.GetAsync(
            $"{PlatformHarness.ControlPlaneUrl}/api/cells/missing/tenants",
            timeout.Token
        );
        Assert.True(missing.Status == HttpStatusCode.NotFound, missing.Body);
    }

    #endregion
}
