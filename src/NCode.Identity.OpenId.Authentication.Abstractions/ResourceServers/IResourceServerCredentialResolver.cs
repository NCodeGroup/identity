// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using NCode.Identity.OpenId.Contexts;

namespace NCode.Identity.OpenId.Authentication.ResourceServers;

/// <summary>
/// Resolves resource servers with their effective settings and their own secret keys: the resource servers an access
/// token targets — the tenant's enabled resource servers that own at least one of the token's effective scopes — and
/// the resource server a client acts for. The resolution supplies data only: access-token issuance combines every
/// targeted resource server's settings with the requesting client's, and chooses the token's credentials, itself. The
/// token is always signed with the tenant's key. Register a custom implementation to replace the default behavior.
/// </summary>
// See ADR-1158 and ADR-1168.
// See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
[PublicAPI]
public interface IResourceServerCredentialResolver
{
    /// <summary>
    /// Resolves the resource servers that own at least one of the specified effective scopes within the current
    /// tenant, returning their audiences, effective settings, and own secret-key providers. When
    /// <paramref name="requestedResources"/> is non-empty (RFC 8707 Resource Indicators), the result is narrowed to
    /// those resource servers; a requested resource that does not correspond to an enabled resource server owning one
    /// of the effective scopes is rejected with an <c>invalid_target</c> error.
    /// </summary>
    /// <param name="openIdContext">The <see cref="OpenIdContext"/> for the current request.</param>
    /// <param name="effectiveScopes">The effective scopes the access token is being issued for.</param>
    /// <param name="requestedResources">The <c>resource</c> indicators (RFC 8707) that narrow the token's audience, or
    /// an empty collection to target every resource server owning an effective scope.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>The <see cref="ValueTask"/> that represents the asynchronous operation, containing the
    /// <see cref="ResourceServerCredentialResolution"/>. The caller owns the returned resolution and must dispose it.</returns>
    ValueTask<ResourceServerCredentialResolution> ResolveAsync(
        OpenIdContext openIdContext,
        IReadOnlyCollection<string> effectiveScopes,
        IReadOnlyCollection<string> requestedResources,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Resolves the enabled resource server with the specified opaque identifier within the current tenant — the
    /// resource server a client acts for — returning its audience, scopes, effective settings, and own secret-key
    /// provider.
    /// </summary>
    /// <param name="openIdContext">The <see cref="OpenIdContext"/> for the current request.</param>
    /// <param name="resourceServerId">The opaque identifier of the resource server.</param>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that may be used to cancel the asynchronous operation.</param>
    /// <returns>The <see cref="ValueTask"/> that represents the asynchronous operation, containing the
    /// <see cref="ResourceServerCredentialResolution"/> that carries the resource server, or no resource server when
    /// none is enabled with that identifier. The caller owns the returned resolution and must dispose it.</returns>
    ValueTask<ResourceServerCredentialResolution> ResolveByIdAsync(
        OpenIdContext openIdContext,
        string resourceServerId,
        CancellationToken cancellationToken
    );
}
