// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Describes a tenant that the directory reserves for or places in a cell.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed record CellTenant
{
    /// <summary>
    /// Gets the identifier of the tenant.
    /// </summary>
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the issuer of the tenant, or <c>null</c> when the directory holds none.
    /// </summary>
    public string? Issuer { get; init; }

    /// <summary>
    /// Gets the identifier of the team that owns the tenant, or <c>null</c> when the directory holds none.
    /// </summary>
    public string? TeamId { get; init; }

    /// <summary>
    /// Gets the state of the tenant, which is one of the values of <see cref="CellTenantStates"/>.
    /// </summary>
    public required string State { get; init; }

    /// <summary>
    /// Gets the issuers that the tenant gave up by a change of issuer.
    /// </summary>
    public required IReadOnlyList<string> RetiredIssuers { get; init; }
}
