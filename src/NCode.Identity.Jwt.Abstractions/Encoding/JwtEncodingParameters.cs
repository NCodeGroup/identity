// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using JetBrains.Annotations;
using Microsoft.Extensions.Primitives;
using NCode.Jose;
using NCode.Jose.Credentials;

namespace NCode.Identity.Jwt.Encoding;

/// <summary>
/// Contains the parameters used to encode a JSON Web Token (JWT) security token.
/// </summary>
[PublicAPI]
public class JwtEncodingParameters
{
    /// <summary>
    /// Gets the value that will be used in the <c>typ</c> header parameter.
    /// The default value is <c>JWT</c>.
    /// </summary>
    public string TokenType { get; init; } = JoseTokenTypes.Jwt;

    /// <summary>
    /// Gets a value indicating whether the encoder supplies the lifetime claims the JWT does not set — <c>iat</c>,
    /// <c>nbf</c>, and <c>exp</c> — when the encoder is configured to. Set it to <c>false</c> for a JWT that is not a
    /// token with a lifetime, such as a JWT token introspection response (RFC 9701), which carries <c>iat</c> but no
    /// <c>exp</c> so it cannot pass for an access token. The default value is <c>true</c>.
    /// </summary>
    public bool EnsureTokenLifetime { get; init; } = true;

    /// <summary>
    /// Gets a boolean indicating whether to add the secret's <c>kid</c> value (if present) to the JWT header.
    /// The default value is <c>true</c>.
    /// </summary>
    public bool AddKeyIdHeader { get; init; } = true;

    /// <summary>
    /// Gets the <see cref="JoseSigningCredentials"/> that is used to sign the token.
    /// If both <see cref="SigningCredentials"/> and <see cref="EncryptionCredentials"/> are specified, then the result
    /// will be a Nested JWT: the signed JWS is encrypted into a JWE whose <c>cty</c> header is <c>JWT</c>
    /// (<c>RFC 7519</c> §5.2). Both credentials cannot be <c>null</c>.
    /// </summary>
    public JoseSigningCredentials? SigningCredentials { get; init; }

    /// <summary>
    /// Gets the <see cref="JoseEncryptionCredentials"/> that is used to encrypt the token.
    /// If both <see cref="SigningCredentials"/> and <see cref="EncryptionCredentials"/> are specified, then the result
    /// will be a Nested JWT: the signed JWS is encrypted into a JWE whose <c>cty</c> header is <c>JWT</c>
    /// (<c>RFC 7519</c> §5.2). Both credentials cannot be <c>null</c>.
    /// </summary>
    public JoseEncryptionCredentials? EncryptionCredentials { get; init; }

    /// <summary>
    /// Gets the value of the <c>iss</c> claim.
    /// </summary>
    public string? Issuer { get; init; }

    /// <summary>
    /// Gets the value of the <c>aud</c> claim.
    /// </summary>
    public StringValues Audience { get; init; }

    /// <summary>
    /// Gets the value of the <c>iat</c> claim.
    /// </summary>
    public DateTimeOffset? IssuedAt { get; init; }

    /// <summary>
    /// Gets the value of the <c>nbf</c> claim.
    /// </summary>
    public DateTimeOffset? NotBefore { get; init; }

    /// <summary>
    /// Gets the value of the <c>exp</c> claim.
    /// </summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>
    /// Gets the collection of <see cref="Claim"/> values that will be added to the payload.
    /// </summary>
    public IEnumerable<Claim>? SubjectClaims { get; init; }

    /// <summary>
    /// Gets the extra claims that will be added to the payload.
    /// </summary>
    public IReadOnlyDictionary<string, object>? ExtraPayloadClaims { get; init; }

    /// <summary>
    /// Gets the extra claims that will be added to the signature header.
    /// </summary>
    public IReadOnlyDictionary<string, object>? ExtraSignatureHeaderClaims { get; init; }

    /// <summary>
    /// Gets the extra claims that will be added to the encryption header.
    /// </summary>
    public IReadOnlyDictionary<string, object>? ExtraEncryptionHeaderClaims { get; init; }
}
