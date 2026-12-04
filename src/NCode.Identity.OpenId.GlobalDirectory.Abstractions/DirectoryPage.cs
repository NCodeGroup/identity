// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Describes one page of a directory listing, ordered by the listing's identifier.
/// </summary>
/// <typeparam name="TItem">The type of the items that the listing holds.</typeparam>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed record DirectoryPage<TItem>
{
    /// <summary>
    /// Gets the items of the page.
    /// </summary>
    public required IReadOnlyList<TItem> Items { get; init; }

    /// <summary>
    /// Gets the continuation that lists the page after this one, or <c>null</c> when this page is the last. The
    /// continuation is opaque to a caller.
    /// </summary>
    public string? Continuation { get; init; }
}
