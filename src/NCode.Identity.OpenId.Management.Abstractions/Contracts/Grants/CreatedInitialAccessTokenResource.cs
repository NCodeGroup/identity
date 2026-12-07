// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using JetBrains.Annotations;
using NCode.Buffers;
using NCode.Identity.Secrets.Persistence;

namespace NCode.Identity.OpenId.Management.Contracts.Grants;

/// <summary>
/// Represents a newly minted initial access token (RFC 7591). The <see cref="InitialAccessToken"/> value is revealed
/// exactly once at creation and never again, because the grant store persists only its salted hash. The token
/// registers one client.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class CreatedInitialAccessTokenResource
{
    /// <summary>
    /// Gets the one-time initial access token as text in a <see cref="Secret{T}"/>, which never prints it. The bearer
    /// presents it to the registration endpoint; it is never retrievable again and should be delivered to the
    /// registrant securely.
    /// </summary>
    [JsonConverter(typeof(RevealedSecretJsonConverter))]
    public required Secret<char> InitialAccessToken { get; init; }

    /// <summary>
    /// Gets the opaque, server-generated public identifier of the persisted grant backing the token, used to revoke it
    /// through the grant management endpoint.
    /// </summary>
    public required string GrantId { get; init; }

    /// <summary>
    /// Gets the identifier of the tenant that owns the token.
    /// </summary>
    public required string TenantId { get; init; }

    /// <summary>
    /// Gets the optional human-readable description recorded with the token.
    /// </summary>
    public required string? Description { get; init; }

    /// <summary>
    /// Gets the identifier of the resource server the token is scoped to, or <c>null</c> when it registers ordinary
    /// clients.
    /// </summary>
    public string? ResourceServerId { get; init; }

    /// <summary>
    /// Gets when the token was created.
    /// </summary>
    public required DateTimeOffset CreatedWhen { get; init; }

    /// <summary>
    /// Gets when the token expires.
    /// </summary>
    public required DateTimeOffset ExpiresWhen { get; init; }
}
