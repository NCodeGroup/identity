// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Jose.Algorithms;

namespace NCode.Identity.OpenId.Settings;

/// <summary>
/// The OpenID Foundation <b>FAPI 2.0 Security Profile</b>, defined in one place: the setting ceilings it injects into
/// the merge lattice and the request-time requirement objects it composes.
/// </summary>
internal sealed class Fapi2SecurityProfile : ISecurityProfile
{
    // FAPI 2.0 §5.4 permits PS256, ES256 and "EdDSA (using the Ed25519 variant)" for every JWT the parties create or
    // process. Ed25519 is the fully-specified identifier for exactly that variant (RFC 9864); the polymorphic EdDSA is
    // excluded, because it also accepts an Ed448 key. Intersected with the registered algorithms, Ed25519 applies only
    // when the EdDSA package is registered.
    // See NCodeGroup/Jose ADR-1392: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md
    private static string[] SigningAlgorithms { get; } =
    [
        AlgorithmCodes.DigitalSignature.RsaSsaPssSha256,
        AlgorithmCodes.DigitalSignature.EcdsaSha256,
        AlgorithmCodes.DigitalSignature.Ed25519,
    ];

    // FAPI 2.0 permits only strong (asymmetric / mutual-TLS) client authentication.
    private static string[] TokenEndpointAuthMethods { get; } =
    [
        OpenIdProtocol.ClientAuthenticationMethods.PrivateKeyJwt,
        OpenIdProtocol.ClientAuthenticationMethods.TlsClientAuth,
        OpenIdProtocol.ClientAuthenticationMethods.SelfSignedTlsClientAuth,
    ];

    /// <inheritdoc />
    public string ProfileName => OpenIdConstants.SecurityProfiles.Fapi2;

    /// <inheritdoc />
    public IReadOnlyCollection<ISecurityProfileRequirement> Requirements { get; } =
    [
        // A public client is rejected at the authorization endpoint (the token endpoint rejects it via the permitted
        // token_endpoint_auth_methods_supported ceiling).
        new ConfidentialClientRequirement(),
        // A client_assertion may only target the issuer identifier (FAPI 2.0 §5.3.2.1).
        new IssuerOnlyAssertionAudienceRequirement(),
        // A request object is addressed to the issuer, which no client setting may replace (FAPI 2.0 Message Signing
        // §5.3.1).
        new IssuerOnlyRequestObjectAudienceRequirement(),
    ];

    /// <inheritdoc />
    public void ApplyCeilingSettings(ISecurityProfileCeilingBuilder ceiling)
    {
        // Every access token must be DPoP- or mutual-TLS-bound (Or floor), enforced at the token endpoint and again at
        // issuance together with every targeted resource server's requirement (ADR-1158).
        ceiling.Set(OpenIdSettingKeys.AccessTokenSenderConstraintRequired, true);

        // Signing algorithms → PS256 / ES256 / Ed25519 for every JWT, DPoP proofs included (Intersect ceilings narrow
        // the advertised/accepted set).
        ceiling.Set(OpenIdSettingKeys.IdTokenSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(OpenIdSettingKeys.AccessTokenSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(OpenIdSettingKeys.UserInfoSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(OpenIdSettingKeys.IntrospectionSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(OpenIdSettingKeys.AuthorizationSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(OpenIdSettingKeys.RequestObjectSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(OpenIdSettingKeys.DPoPSigningAlgValuesSupported, SigningAlgorithms);
        ceiling.Set(
            OpenIdSettingKeys.TokenEndpointAuthSigningAlgValuesSupported,
            SigningAlgorithms
        );

        // Strong client authentication only, and code-only / PKCE-S256 authorization (Intersect ceilings).
        ceiling.Set(OpenIdSettingKeys.TokenEndpointAuthMethodsSupported, TokenEndpointAuthMethods);
        ceiling.Set(
            OpenIdSettingKeys.ResponseTypesSupported,
            (IReadOnlyCollection<string>)[OpenIdProtocol.ResponseTypes.Code]
        );
        ceiling.Set(
            OpenIdSettingKeys.CodeChallengeMethodsSupported,
            (IReadOnlyCollection<string>)[OpenIdProtocol.CodeChallengeMethods.S256]
        );

        // Require PKCE and PAR (Or floors cannot be un-required by a child).
        ceiling.Set(OpenIdSettingKeys.RequireCodeChallenge, true);
        ceiling.Set(OpenIdSettingKeys.RequirePushedAuthorizationRequests, true);

        // FAPI 2.0 §5.3.2.1 Note 1: a server that rotates refresh tokens lets the client retry with the rotated token
        // (Or floor), so a client whose refresh tokens rotate needs a reuse interval (ADR-1217).
        ceiling.Set(OpenIdSettingKeys.RefreshTokenRotationRetryRequired, true);

        // Short-lived authorization code and PAR request_uri (Min ceilings can only be shortened by a child).
        var authorizationCodeLifetime = TimeSpan.FromSeconds(60);
        ceiling.Set(OpenIdSettingKeys.AuthorizationCodeLifetime, authorizationCodeLifetime);
        var pushedAuthorizationRequestLifetime = TimeSpan.FromSeconds(90);
        ceiling.Set(
            OpenIdSettingKeys.PushedAuthorizationRequestLifetime,
            pushedAuthorizationRequestLifetime
        );

        // Tight clock skew for signed request objects / client assertions (Min ceiling): FAPI 2.0 allows at most a
        // 60-second future tolerance when validating token time claims, so a child may only reduce it further.
        var clockSkew = TimeSpan.FromSeconds(60);
        ceiling.Set(OpenIdSettingKeys.ClockSkew, clockSkew);

        // Pin the client-assertion lifetime at the secure default (Min ceiling) so raising the platform-wide value for
        // other clients never extends to a FAPI client (ADR-1187).
        var clientAssertionMaxLifetime = TimeSpan.FromMinutes(5);
        ceiling.Set(OpenIdSettingKeys.ClientAssertionMaxLifetime, clientAssertionMaxLifetime);

        // A request object carries 'nbf' and 'exp', at most 60 minutes apart (FAPI 2.0 Message Signing §5.3.1,
        // FAPI 1.0 Advanced §5.2.2); pinned so raising the platform-wide values never extends to a FAPI client (ADR-1187).
        var requestObjectMaxLifetime = TimeSpan.FromMinutes(60);
        ceiling.Set(OpenIdSettingKeys.RequestObjectMaxLifetime, requestObjectMaxLifetime);
        ceiling.Set(OpenIdSettingKeys.RequestObjectNotBeforeRequired, true);

        // FAPI 2.0 §5.3.2.2-8: no http redirect URI except a native client's loopback redirect (RFC 8252 §7.3);
        // private-use schemes stay permitted (ADR-1203).
        ceiling.Set(
            OpenIdSettingKeys.RedirectUriKindsSupported,
            (IReadOnlyCollection<string>)
                [
                    OpenIdConstants.RedirectUriKinds.Https,
                    OpenIdConstants.RedirectUriKinds.Loopback,
                    OpenIdConstants.RedirectUriKinds.PrivateUse,
                ]
        );
    }

    /// <inheritdoc />
    public void ApplyDefaultSettings(ISecurityProfileDefaultsBuilder defaults)
    {
        // The protocol default for both signed responses is RS256, which the signing ceilings above exclude, so a client
        // that registers no algorithm would fail at issuance; PS256 is the compliant default, and a client may still
        // register ES256 or Ed25519 (ADR-1148, ADR-1155).
        defaults.Set(
            OpenIdSettingKeys.IdTokenSignedResponseAlg,
            AlgorithmCodes.DigitalSignature.RsaSsaPssSha256
        );
        defaults.Set(
            OpenIdSettingKeys.IntrospectionSignedResponseAlg,
            AlgorithmCodes.DigitalSignature.RsaSsaPssSha256
        );
        defaults.Set(
            OpenIdSettingKeys.AuthorizationSignedResponseAlg,
            AlgorithmCodes.DigitalSignature.RsaSsaPssSha256
        );

        // FAPI 2.0 §5.3.2.1-9 forbids rotating the sender-constrained refresh tokens of its confidential clients except
        // in extraordinary circumstances, so a platform-wide 'always' is not inherited; the scope that selects the profile
        // may still choose 'always' (ADR-1216).
        defaults.Set(
            OpenIdSettingKeys.RefreshTokenRotationPolicy,
            OpenIdConstants.RefreshTokenRotationPolicy.Unbound
        );
    }
}
