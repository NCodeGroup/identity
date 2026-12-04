// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text.Json;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Platform;

/// <summary>
/// Proves that the control-plane cell reports how far each workload cell has read the global directory's change feed,
/// whether or not the cell answers, and that the control-plane cell itself carries no position.
/// </summary>
public class CellFeedPositionTests
{
    private const string TeamId = "acme";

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

    private static async ValueTask CreateTeamAsync(
        PlatformHarness.ManagementCaller administrator,
        CancellationToken cancellationToken
    )
    {
        using var response = await administrator.SendAsync(
            HttpMethod.Post,
            $"{PlatformHarness.ControlPlaneUrl}/api/teams",
            new
            {
                teamId = TeamId,
                displayName = TeamId,
                isDisabled = false,
                settings = new { },
            },
            cancellationToken
        );
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Created, body);
    }

    private static async ValueTask<JsonElement> GetCellAsync(
        PlatformHarness.ManagementCaller administrator,
        string cellName,
        CancellationToken cancellationToken
    )
    {
        var cell = await administrator.GetAsync(
            $"{PlatformHarness.ControlPlaneUrl}/api/cells/{cellName}",
            cancellationToken
        );
        Assert.True(cell.Status == HttpStatusCode.OK, cell.Body);
        return JsonElement.Parse(cell.Body);
    }

    private static long? TryGetFeedValue(JsonElement cell, string name) =>
        cell.TryGetProperty("feed", out var feed)
        && feed.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
            ? value.GetInt64()
            : null;

    #endregion

    #region GetCell Tests

    [Fact]
    public async Task GetCell_WhenTheCellAppliesAChange_ReportsItsPositionAtTheFeedsNewestSequence()
    {
        using var timeout = CreateTimeout();
        await using var platform = await PlatformHarness.StartAsync(timeout.Token);
        var administrator = await StartReplicatedPlatformAsync(platform, timeout.Token);

        var before = await GetCellAsync(administrator, PlatformHarness.CellAName, timeout.Token);
        var keptLatestSequence = TryGetFeedValue(before, "latestSequence") ?? 0;

        await CreateTeamAsync(administrator, timeout.Token);
        await platform.WaitForTeamAsync(PlatformHarness.CellAName, TeamId, timeout.Token);

        await platform.WaitUntilAsync(
            async () =>
            {
                var cell = await GetCellAsync(
                    administrator,
                    PlatformHarness.CellAName,
                    timeout.Token
                );
                var latestSequence = TryGetFeedValue(cell, "latestSequence");
                var sequence = TryGetFeedValue(cell, "sequence");
                return latestSequence > keptLatestSequence && sequence == latestSequence;
            },
            "the cell reads the feed from the newest sequence",
            timeout.Token
        );

        var after = await GetCellAsync(administrator, PlatformHarness.CellAName, timeout.Token);
        var feed = after.GetProperty("feed");
        Assert.Equal(JsonValueKind.String, feed.GetProperty("readWhen").ValueKind);
    }

    [Fact]
    public async Task GetCell_WhenTheCellDoesNotAnswer_StillReportsItsPosition()
    {
        using var timeout = CreateTimeout();
        await using var platform = await PlatformHarness.StartAsync(timeout.Token);
        var administrator = await StartReplicatedPlatformAsync(platform, timeout.Token);

        platform.Router.Stop(PlatformHarness.CellBName);

        try
        {
            var cell = await GetCellAsync(administrator, PlatformHarness.CellBName, timeout.Token);
            var latestSequence = TryGetFeedValue(cell, "latestSequence");
            Assert.NotNull(latestSequence);
        }
        finally
        {
            platform.Router.Start(PlatformHarness.CellBName);
        }
    }

    [Fact]
    public async Task GetCell_WhenTheCellIsTheControlPlane_CarriesNoFeed()
    {
        using var timeout = CreateTimeout();
        await using var platform = await PlatformHarness.StartAsync(timeout.Token);
        var administrator = await StartReplicatedPlatformAsync(platform, timeout.Token);

        var cell = await GetCellAsync(
            administrator,
            PlatformHarness.ControlPlaneName,
            timeout.Token
        );

        Assert.False(cell.TryGetProperty("feed", out _));
    }

    #endregion
}
