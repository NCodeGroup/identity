// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.Management.Contracts.GlobalDirectory;

/// <summary>
/// Represents one team identifier that the global directory retired, as the control-plane cell lists it. It carries no
/// surrogate key.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class RetiredTeamIdResource
{
    /// <summary>
    /// Gets the retired identifier of the team.
    /// </summary>
    public required string TeamId { get; init; }

    /// <summary>
    /// Gets the time when the team was retired.
    /// </summary>
    public required DateTimeOffset RetiredWhen { get; init; }
}
