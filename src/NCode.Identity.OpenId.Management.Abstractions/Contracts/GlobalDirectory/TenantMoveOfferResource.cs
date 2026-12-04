// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.Management.Contracts.GlobalDirectory;

/// <summary>
/// Represents one unexpired offer to move a tenant from one cell to another that the global directory holds, as the
/// control-plane cell lists it. It carries no surrogate key.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class TenantMoveOfferResource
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
