// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.Management.Contracts.Cells;

/// <summary>
/// Represents one tenant that the global directory reserves for or places in a cell, as the control-plane cell lists
/// it. It carries no surrogate key.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class CellTenantResource
{
    /// <summary>
    /// Gets the identifier of the tenant.
    /// </summary>
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the issuer of the tenant, or <see langword="null"/> when the directory holds none.
    /// </summary>
    public string? Issuer { get; init; }

    /// <summary>
    /// Gets the identifier of the team that owns the tenant, or <see langword="null"/> when the directory holds none.
    /// </summary>
    public string? TeamId { get; init; }

    /// <summary>
    /// Gets the state of the tenant's record in the directory: <c>reserved</c> or <c>placed</c>.
    /// </summary>
    public required string State { get; init; }

    /// <summary>
    /// Gets the issuers the tenant gave up by a change of issuer.
    /// </summary>
    public required IReadOnlyList<string> RetiredIssuers { get; init; }
}
