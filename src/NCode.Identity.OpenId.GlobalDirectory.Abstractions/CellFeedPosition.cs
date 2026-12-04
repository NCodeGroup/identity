// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Describes how far a cell has read the global directory's change feed, as the directory recorded at the cell's last
/// read.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed record CellFeedPosition
{
    /// <summary>
    /// Gets the sequence that the cell sent, as the position it had applied, in its last read of the change feed, or
    /// <c>null</c> before its first read.
    /// </summary>
    public long? Sequence { get; init; }

    /// <summary>
    /// Gets the time of the cell's last read of the change feed, or <c>null</c> before its first read.
    /// </summary>
    public DateTimeOffset? ReadWhen { get; init; }

    /// <summary>
    /// Gets the newest sequence of the change feed, or <c>0</c> when the feed holds no change.
    /// </summary>
    public required long LatestSequence { get; init; }
}
