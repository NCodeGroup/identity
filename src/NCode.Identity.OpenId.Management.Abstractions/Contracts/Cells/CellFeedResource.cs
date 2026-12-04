// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.Management.Contracts.Cells;

/// <summary>
/// Represents how far a cell has read the global directory's change feed, as the directory recorded at the cell's last
/// read.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class CellFeedResource
{
    /// <summary>
    /// Gets the sequence the cell sent, as the position it had applied, in its last read, or <see langword="null"/>
    /// before its first read.
    /// </summary>
    public long? Sequence { get; init; }

    /// <summary>
    /// Gets the time of the cell's last read, or <see langword="null"/> before its first read.
    /// </summary>
    public DateTimeOffset? ReadWhen { get; init; }

    /// <summary>
    /// Gets the newest sequence of the change feed.
    /// </summary>
    public required long LatestSequence { get; init; }
}
