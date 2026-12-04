// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Stores;

/// <summary>
/// Records the reads of the change feed that a cell makes, so that the directory reports how far each cell has read.
/// </summary>
internal interface ICellFeedReadRecorder
{
    /// <summary>
    /// Records on a cell's record the sequence it sent in a read of the change feed and the time of the read. A failure
    /// to record is logged and never thrown; a cancelled <paramref name="cancellationToken"/> still cancels the read.
    /// </summary>
    /// <param name="cell">The name of the cell that read the change feed.</param>
    /// <param name="sequence">The sequence that the cell sent: the position it asked the change feed from.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>A <see cref="ValueTask"/> that completes when the read is recorded or the failure is logged.</returns>
    ValueTask RecordReadAsync(string cell, long sequence, CancellationToken cancellationToken);
}
