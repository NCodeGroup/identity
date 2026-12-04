// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Describes a tenant identifier that the directory retired, which is never reissued.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed record RetiredTenantId
{
    /// <summary>
    /// Gets the retired identifier of the tenant.
    /// </summary>
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the time when the tenant was retired.
    /// </summary>
    public required DateTimeOffset RetiredWhen { get; init; }

    /// <summary>
    /// Gets every issuer that the tenant gave up, by a change of issuer or by its retirement.
    /// </summary>
    public required IReadOnlyList<string> RetiredIssuers { get; init; }
}
