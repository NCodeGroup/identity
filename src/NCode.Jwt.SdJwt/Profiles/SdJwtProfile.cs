// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Frozen;
using JetBrains.Annotations;

namespace NCode.Jwt.SdJwt.Profiles;

/// <summary>
/// A profile of the Selective Disclosure JWT (SD-JWT) format, such as SD-JWT VC, expressed as data: the <c>typ</c> of
/// the issuer-signed JWT, the claims that must be present in its payload as non-empty strings, and the claims that are
/// never selectively disclosable, in whole or in part, beside <c>iss</c>, <c>nbf</c>, <c>exp</c> and <c>cnf</c>, which
/// the format itself protects. A required claim is judged on the issuer-signed payload before any disclosure is
/// resolved, so it is protected whether or not it is listed as such. The issuer applies the profile when it issues and
/// the verifier when it verifies, so the two agree on one definition.
/// </summary>
/// <param name="name">The name of the profile.</param>
/// <param name="tokenType">The <c>typ</c> JOSE header value of the issuer-signed JWT, matched by the media-type rules
/// of RFC 7515 §4.1.9.</param>
/// <param name="requiredClaims">The names of the claims that must be present in the issuer-signed JWT payload as
/// non-empty strings.</param>
/// <param name="protectedClaims">The names of the top-level claims that are never selectively disclosable, in whole or
/// in part, beside the required claims: an issuer refuses to make one or any part of one disclosable, and a verifier
/// refuses a disclosure that discloses one and any digest beneath one.</param>
// See ADR-1405.
[PublicAPI]
public sealed class SdJwtProfile(
    string name,
    string tokenType,
    IEnumerable<string> requiredClaims,
    IEnumerable<string> protectedClaims
)
{
    /// <summary>
    /// Gets the name of the profile.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the <c>typ</c> JOSE header value of the issuer-signed JWT.
    /// </summary>
    public string TokenType { get; } = tokenType;

    /// <summary>
    /// Gets the names of the claims that must be present in the issuer-signed JWT payload as non-empty strings.
    /// </summary>
    public FrozenSet<string> RequiredClaims { get; } =
        requiredClaims.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Gets the names of the top-level claims that are never selectively disclosable, in whole or in part: the claims
    /// the profile protects and the claims it requires, which are read from the issuer-signed payload before any
    /// disclosure is resolved.
    /// </summary>
    public FrozenSet<string> ProtectedClaims { get; } =
        protectedClaims.Concat(requiredClaims).ToFrozenSet(StringComparer.Ordinal);
}
