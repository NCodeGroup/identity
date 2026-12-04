// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Xunit;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

public sealed class DefaultDirectoryStoreCellFeedTests : DefaultDirectoryStoreTestBase
{
    private async ValueTask RegisterCellAsync(CancellationToken cancellationToken = default) =>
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

    #region GetFeedPositionOrDefaultAsync Tests

    [Fact]
    public async Task GetFeedPositionOrDefaultAsync_WhenTheCellIsUnknown_ReturnsNull()
    {
        await RegisterCellAsync();

        var position = await Cells.GetFeedPositionOrDefaultAsync("unknown", CancellationToken.None);

        Assert.Null(position);
    }

    [Fact]
    public async Task GetFeedPositionOrDefaultAsync_WhenTheCellHasNotReadTheFeed_ReturnsNoSequenceAndNoReadTime()
    {
        await RegisterCellAsync();

        var position = await Cells.GetFeedPositionOrDefaultAsync(CellName, CancellationToken.None);

        Assert.NotNull(position);
        Assert.Null(position.Sequence);
        Assert.Null(position.ReadWhen);
        Assert.Equal(0, position.LatestSequence);
    }

    [Fact]
    public async Task GetFeedPositionOrDefaultAsync_WhenTheCellHasReadTheFeed_ReturnsItsReadAndTheNewestSequence()
    {
        await RegisterCellAsync();
        await Platform.PublishAsync(
            new PlatformDocument
            {
                Settings = JsonElement.Parse(SettingsWithLimit(null)),
                Sequence = 0,
            },
            CancellationToken.None
        );
        var readWhen = TimeProvider.GetUtcNow();
        await SetCellFeedReadAsync(CellName, 1, readWhen);

        var position = await Cells.GetFeedPositionOrDefaultAsync(CellName, CancellationToken.None);

        Assert.NotNull(position);
        Assert.Equal(1, position.Sequence);
        Assert.Equal(readWhen, position.ReadWhen);
        Assert.Equal(1, position.LatestSequence);
    }

    [Fact]
    public async Task GetFeedPositionOrDefaultAsync_WhenTheCellIsRetired_ReturnsItsLastRead()
    {
        await RegisterCellAsync();
        var readWhen = TimeProvider.GetUtcNow();
        await SetCellFeedReadAsync(CellName, 3, readWhen);
        await CellRegistry.RetireAsync(CellName, CancellationToken.None);

        var position = await Cells.GetFeedPositionOrDefaultAsync(CellName, CancellationToken.None);

        Assert.NotNull(position);
        Assert.Equal(3, position.Sequence);
        Assert.Equal(readWhen, position.ReadWhen);
    }

    #endregion
}
