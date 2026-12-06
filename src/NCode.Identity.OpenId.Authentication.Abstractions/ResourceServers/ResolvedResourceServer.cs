// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using NCode.Identity.Settings;
using NCode.Jose.Secrets.Collections;

namespace NCode.Identity.OpenId.Authentication.ResourceServers;

/// <summary>
/// Represents a resolved resource server — one of the audiences an access token targets at issuance, or the resource
/// server a caller acts for at token introspection — carrying the scopes it owns, the effective settings that bound
/// the access tokens issued for it, and its own secret keys.
/// </summary>
// See ADR-1158 and ADR-1168.
// See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
[PublicAPI]
public sealed class ResolvedResourceServer
{
    /// <summary>
    /// Gets the opaque identifier of the resource server.
    /// </summary>
    public required string ResourceServerId { get; init; }

    /// <summary>
    /// Gets the audience identifier of the resource server (its <c>aud</c> value).
    /// </summary>
    public required string Identifier { get; init; }

    /// <summary>
    /// Gets the values of the scopes the resource server owns.
    /// </summary>
    public required IReadOnlyCollection<string> Scopes { get; init; }

    /// <summary>
    /// Gets a value indicating whether the resource server is a reserved, system-owned resource server — one whose
    /// access tokens the OpenID Provider's own endpoints read. A system resource server never decrypts the tokens
    /// issued for it: they are encrypted, when required, to the tenant's key.
    /// </summary>
    public required bool IsSystem { get; init; }

    /// <summary>
    /// Gets the resource server's effective settings — the platform's baseline merged with the team's, the tenant's and
    /// then the resource server's persisted overrides. The settings among them that apply to resource servers bound every access
    /// token issued for it: they are combined with the requesting client's effective settings, and with those of every
    /// other resource server the token targets, by their lattice merges.
    /// </summary>
    public required IReadOnlySettingCollection EffectiveSettings { get; init; }

    /// <summary>
    /// Gets the provider of the resource server's own secret keys — the keys an access token can be encrypted to so
    /// that only this resource server can read it. The provider is owned by the
    /// <see cref="ResourceServerCredentialResolution"/> that carries this resource server and is released when the
    /// resolution is disposed. Access tokens are never signed with a resource server's key.
    /// </summary>
    public required ISecretKeyCollectionProvider SecretsProvider { get; init; }
}
