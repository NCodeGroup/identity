// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Http;
using NCode.Buffers;
using NCode.Identity.AspNetCore;
using NCode.Identity.Bff.Frontends;
using NCode.Identity.OpenId.Client;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;

namespace NCode.Identity.Bff.Endpoints;

/// <summary>
/// Handles <c>GET /bff/jwks</c>, which publishes the public keys of the request's frontend's client-authentication key
/// ring as a JSON Web Key Set (RFC 7517 §5), so the OpenID Provider reads them from the client's registered
/// <c>jwks_uri</c>. The set holds only public keys and is answered without credentials, so any origin may read it, such
/// as the OpenID Provider's setup wizard.
/// </summary>
internal class BffJwksHandler(
    IClientKeyRingProvider keyRingProvider,
    IJsonWebKeyProjectionCatalog jsonWebKeyProjectionCatalog,
    BffFrontendCatalog frontends
)
{
    private const string JsonContentType = "application/json; charset=utf-8";

    private IClientKeyRingProvider KeyRingProvider { get; } = keyRingProvider;
    private IJsonWebKeyProjectionCatalog JsonWebKeyProjectionCatalog { get; } =
        jsonWebKeyProjectionCatalog;
    private BffFrontendCatalog Frontends { get; } = frontends;

    /// <summary>
    /// Writes the public keys of the client-authentication key ring.
    /// </summary>
    /// <param name="httpContext">The current request.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <exception cref="InvalidOperationException">No client-authentication key ring is configured.</exception>
    public virtual ValueTask HandleAsync(
        HttpContext httpContext,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var frontend = Frontends.GetRequired(httpContext);
        var keyRing = frontend.Options.ClientAuthentication.KeyRing;
        if (string.IsNullOrWhiteSpace(keyRing))
            throw new InvalidOperationException(
                $"Bff:Frontends:{frontend.Name}:ClientAuthentication:KeyRing must be set to publish the BFF's keys."
            );

        // Each key type's JSON Web Key projection exports its public JWK; a key with no public part, such as a shared
        // secret, is omitted.
        var keys = new List<JsonWebKey>();
        foreach (var secretKey in KeyRingProvider.GetKeyRing(keyRing))
        {
            if (
                JsonWebKeyProjectionCatalog.TryGet(secretKey.KeyType, out var projection)
                && projection.ExportPublicKey(secretKey) is { } jwk
            )
                keys.Add(jwk);
        }

        var json = new JsonWebKeySet(keys).ToJsonString();

        // No cache may hold a key set that a rotation has replaced.
        var response = httpContext.Response;
        response.SetNoStore();

        // The set holds only public keys and is answered without credentials, so any page may read it.
        response.Headers.AccessControlAllowOrigin = "*";
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = JsonContentType;
        var writeTask = response.WriteAsync(json, SecureEncoding.UTF8, cancellationToken);
        return new ValueTask(writeTask);
    }
}
