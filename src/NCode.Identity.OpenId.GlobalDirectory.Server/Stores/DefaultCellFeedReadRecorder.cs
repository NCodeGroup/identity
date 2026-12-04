// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NCode.Identity.OpenId.GlobalDirectory.Server.Logging;

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

/// <summary>
/// Provides the <see cref="DirectoryDbContext"/> implementation of <see cref="ICellFeedReadRecorder"/>: one update of
/// the cell's record that holds the sequence of the read and its time.
/// </summary>
// See ADR-1537.
internal class DefaultCellFeedReadRecorder(
    IDbContextFactory<DirectoryDbContext> dbContextFactory,
    TimeProvider timeProvider,
    ILogger<DefaultCellFeedReadRecorder> logger
) : ICellFeedReadRecorder
{
    private IDbContextFactory<DirectoryDbContext> DbContextFactory { get; } = dbContextFactory;

    private TimeProvider TimeProvider { get; } = timeProvider;

    private ILogger<DefaultCellFeedReadRecorder> Logger { get; } = logger;

    /// <inheritdoc />
    public async ValueTask RecordReadAsync(
        string cell,
        long sequence,
        CancellationToken cancellationToken
    )
    {
        long? feedSequence = sequence;
        DateTimeOffset? readWhen = TimeProvider.GetUtcNow();

        try
        {
            await using var dbContext = await DbContextFactory.CreateDbContextAsync(
                cancellationToken
            );
            await dbContext
                .Cells.Where(entity => entity.Name == cell)
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(entity => entity.FeedSequence, feedSequence)
                            .SetProperty(entity => entity.FeedReadWhen, readWhen),
                    cancellationToken
                );
        }
        // A timeout throws OperationCanceledException with the token untouched; only a cancelled token ends the read.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            Logger.CellFeedReadNotRecorded(cell, exception);
        }
    }
}
