// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Describes a team identifier that the directory retired, which is never reissued.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed record RetiredTeamId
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
