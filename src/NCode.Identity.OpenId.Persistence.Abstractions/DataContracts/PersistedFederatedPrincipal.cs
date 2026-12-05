// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using JetBrains.Annotations;
using NCode.Identity.Persistence;
using NCode.Jose.Json;

namespace NCode.Identity.OpenId.Persistence.DataContracts;

/// <summary>
/// Contains the data for a persisted federated principal: a tenant-scoped representation of a human actor that owns
/// many external connection identities (<see cref="PersistedFederatedIdentity"/>). The principal's
/// <see cref="PrincipalId"/> is the stable, server-generated identifier that authority references and that is emitted
/// as the <c>sub</c> claim.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class PersistedFederatedPrincipal : ISupportTenantId, ISupportConcurrencyToken
{
    /// <summary>
    /// Gets the identifier of the tenant that owns this principal.
    /// </summary>
    [MaxLength(MaxLengths.ResourceId)]
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the server-generated opaque public identifier of the principal.
    /// </summary>
    [MaxLength(OpenIdMaxLengths.PrincipalId)]
    public required string PrincipalId { get; init; }

    /// <summary>
    /// Gets or sets the principal's owner-updatable profile metadata as a free-form JSON object, defaulting to an empty
    /// object <c>{}</c>. This bag is intended to be read, and updated, by the account owner and must never drive
    /// authorization.
    /// </summary>
    public JsonElement ProfileMetadata { get; set; } = JsonElements.EmptyObject;

    /// <summary>
    /// Gets or sets the principal's server-controlled system metadata as a free-form JSON object, defaulting to an
    /// empty object <c>{}</c>. This bag is managed only by the server or an administrator and must never be writable by
    /// the end user, as it may carry authorization-relevant data.
    /// </summary>
    public JsonElement SystemMetadata { get; set; } = JsonElements.EmptyObject;

    /// <summary>
    /// Gets or sets a value indicating whether an administrator blocked the principal, which refuses every token
    /// request for it whatever connection it signs in through. A principal is not blocked unless an administrator
    /// blocks it.
    /// </summary>
    public bool IsBlocked { get; set; }

    /// <inheritdoc />
    [MaxLength(MaxLengths.ConcurrencyToken)]
    public required string ConcurrencyToken { get; set; }
}
