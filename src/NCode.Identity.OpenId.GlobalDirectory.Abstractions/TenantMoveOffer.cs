// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Describes an unexpired offer that the directory holds to move a tenant from one cell to another.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed record TenantMoveOffer
{
    /// <summary>
    /// Gets the identifier of the tenant.
    /// </summary>
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the name of the cell that holds the tenant.
    /// </summary>
    public required string FromCell { get; init; }

    /// <summary>
    /// Gets the name of the cell that the tenant moves to.
    /// </summary>
    public required string ToCell { get; init; }

    /// <summary>
    /// Gets the time when the offer was made.
    /// </summary>
    public required DateTimeOffset CreatedWhen { get; init; }

    /// <summary>
    /// Gets the time when the offer expires.
    /// </summary>
    public required DateTimeOffset ExpiresWhen { get; init; }
}
