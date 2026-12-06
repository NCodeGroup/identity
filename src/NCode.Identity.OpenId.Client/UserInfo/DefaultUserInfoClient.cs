// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net.Http.Headers;
using System.Text.Json;
using NCode.Identity.OpenId.Client.Http;
using NCode.Identity.OpenId.Client.ProofOfPossession;
using NCode.Identity.OpenId.Client.Tokens;
using NCode.Jose;
using NCode.Jwt.Claims;

namespace NCode.Identity.OpenId.Client.UserInfo;

/// <summary>
/// Provides the default implementation of <see cref="IUserInfoClient"/>. It sends a <c>GET</c> to the UserInfo
/// endpoint, or to its mTLS alias for a client that authenticates with mutual TLS, presenting the access token as a
/// bearer token or with a DPoP proof that it retries once with the nonce the endpoint supplies (RFC 9449 §9). It reads
/// the response in the format the client registered: JSON, or a JWT that it validates the way it validates an ID token
/// when the client registered UserInfo signing. It maps the claims the way the JWT stack maps a payload.
/// </summary>
// See ADR-1301.
// See NCodeGroup/Jose ADR-1122: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1122-jwt-claim-values-map-to-and-from-json-by-their-declared-type-alone.md
internal class DefaultUserInfoClient(
    IProviderMetadataResolver metadataResolver,
    ClientRequestSender sender,
    ProviderHttpClient providerHttpClient,
    DPoPKeyResolver dpopKeyResolver,
    ProviderJwtValidator providerJwtValidator,
    IClaimsIdentityFactory claimsIdentityFactory
) : IUserInfoClient
{
    /// <summary>
    /// The authentication type of the identity a UserInfo response maps to.
    /// </summary>
    internal const string AuthenticationType = "UserInfo";

    private const string IssuerMismatch =
        "The UserInfo response names another issuer than the provider.";

    private IProviderMetadataResolver MetadataResolver { get; } = metadataResolver;
    private ClientRequestSender Sender { get; } = sender;
    private ProviderHttpClient ProviderHttpClient { get; } = providerHttpClient;
    private DPoPKeyResolver DPoPKeyResolver { get; } = dpopKeyResolver;
    private ProviderJwtValidator ProviderJwtValidator { get; } = providerJwtValidator;
    private IClaimsIdentityFactory ClaimsIdentityFactory { get; } = claimsIdentityFactory;

    /// <inheritdoc />
    public async ValueTask<UserInfoResult> GetUserInfoAsync(
        ClientRegistration registration,
        UserInfoRequest request,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(registration);
        ArgumentNullException.ThrowIfNull(request);

        var metadata = await MetadataResolver.GetMetadataAsync(
            registration.Authority,
            cancellationToken
        );

        var userInfoEndpoint = metadata.UserInfoEndpoint;
        if (string.IsNullOrEmpty(userInfoEndpoint))
            throw new InvalidOperationException(
                $"The OpenID Provider '{registration.Authority}' does not advertise a UserInfo endpoint."
            );

        // The registration says which format the response takes, so a misconfigured registration fails before a request.
        var profile = ProviderJwtProfile.ForUserInfo(registration, metadata);
        var signed = profile.SigningAlgorithms is { Count: > 0 };

        var userInfoProviderEndpoint = new ProviderEndpoint(
            OpenIdProtocol.MetadataNames.UserInfoEndpoint,
            userInfoEndpoint
        );
        var target = Sender.ResolveTarget(registration, metadata, userInfoProviderEndpoint);

        DPoPProofKey? dpopKey = null;
        if (!string.IsNullOrEmpty(request.DPoPJwkThumbprint))
            dpopKey =
                DPoPKeyResolver.Resolve(registration, metadata, request.DPoPJwkThumbprint)
                ?? throw new InvalidOperationException(
                    $"The client '{registration.ClientId}' cannot present its DPoP-bound access token: it has no DPoP key with the thumbprint the token is bound to."
                );

        var response = await SendOnceAsync(
            target,
            request.AccessToken,
            dpopKey,
            signed,
            cancellationToken
        );
        if (dpopKey is not null && !string.IsNullOrEmpty(response.DPoPNonce))
        {
            dpopKey.RecordNonce(target.Uri, response.DPoPNonce);

            // RFC 9449 §9: a resource that requires a nonce answers use_dpop_nonce with one; retry exactly once.
            if (IsUseDPoPNonce(response))
            {
                response = await SendOnceAsync(
                    target,
                    request.AccessToken,
                    dpopKey,
                    signed,
                    cancellationToken
                );

                if (!string.IsNullOrEmpty(response.DPoPNonce))
                    dpopKey.RecordNonce(target.Uri, response.DPoPNonce);
            }
        }

        return await ReadResultAsync(response, request, metadata, profile, cancellationToken);
    }

    private static bool IsUseDPoPNonce(ProviderHttpResponse response) =>
        ProtocolErrorReader.TryReadChallenge(response, out var error)
        && string.Equals(
            error.Error,
            OpenIdProtocol.ErrorCodes.UseDPoPNonce,
            StringComparison.Ordinal
        );

    private async ValueTask<ProviderHttpResponse> SendOnceAsync(
        ProviderTarget target,
        string accessToken,
        DPoPProofKey? dpopKey,
        bool signed,
        CancellationToken cancellationToken
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, target.Uri);
        var acceptHeader = new MediaTypeWithQualityHeaderValue(
            signed ? OpenIdProtocol.MediaTypes.Jwt : OpenIdProtocol.MediaTypes.Json
        );
        request.Headers.Accept.Add(acceptHeader);

        if (dpopKey is null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                OpenIdProtocol.TokenTypes.Bearer,
                accessToken
            );
        }
        else
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                OpenIdProtocol.TokenTypes.DPoP,
                accessToken
            );
            var dpopProof = await dpopKey.CreateProofAsync(
                HttpMethod.Get,
                target.Uri,
                accessToken,
                cancellationToken
            );
            request.Headers.TryAddWithoutValidation(OpenIdProtocol.DPoP.HeaderName, dpopProof);
        }

        return await ProviderHttpClient.SendAsync(
            request,
            target.HttpClientName,
            cancellationToken
        );
    }

    private async ValueTask<UserInfoResult> ReadResultAsync(
        ProviderHttpResponse response,
        UserInfoRequest request,
        OpenIdProviderMetadata metadata,
        ProviderJwtProfile profile,
        CancellationToken cancellationToken
    )
    {
        if (response.StatusCode == ProviderStatusCodes.Status200OK)
            return await ReadClaimsAsync(response, request, metadata, profile, cancellationToken);

        if (
            ProtocolErrorReader.TryReadChallenge(response, out var error)
            || ProtocolErrorReader.TryRead(response, out error)
        )
            return new UserInfoResult(error);

        throw new OpenIdProviderException(
            $"The UserInfo endpoint answered HTTP {response.StatusCode} without an OAuth error."
        );
    }

    private async ValueTask<UserInfoResult> ReadClaimsAsync(
        ProviderHttpResponse response,
        UserInfoRequest request,
        OpenIdProviderMetadata metadata,
        ProviderJwtProfile profile,
        CancellationToken cancellationToken
    )
    {
        var isJwt = string.Equals(
            response.MediaType,
            OpenIdProtocol.MediaTypes.Jwt,
            StringComparison.OrdinalIgnoreCase
        );

        JsonElement? claims;
        if (profile.SigningAlgorithms is { Count: > 0 })
        {
            // A JSON response to a client that registered signing would downgrade it to claims nobody signed.
            if (!isJwt || string.IsNullOrEmpty(response.Jwt))
                return new UserInfoResult(
                    UserInfoFailureCodes.UnsupportedResponse,
                    "The UserInfo response is not a JWT, but the client registered UserInfo signing."
                );

            var issuer =
                metadata.Issuer
                ?? throw new OpenIdProviderException(
                    "The discovery document of the provider lacks the issuer."
                );

            var validation = await ProviderJwtValidator.ValidateAsync(
                response.Jwt,
                issuer,
                profile,
                cancellationToken
            );
            if (!validation.IsValid)
                return new UserInfoResult(validation.FailureCode, validation.FailureReason);

            claims = validation.DecodedJwt.Payload;
        }
        else
        {
            if (isJwt)
                return new UserInfoResult(
                    UserInfoFailureCodes.UnsupportedResponse,
                    "The UserInfo response is a JWT, but the client registered no UserInfo signing."
                );

            claims = response.Json;
        }

        if (
            claims is not { ValueKind: JsonValueKind.Object } claimSet
            || !claimSet.TryGetProperty(JoseClaimNames.Payload.Sub, out var sub)
            || sub.ValueKind != JsonValueKind.String
        )
            return new UserInfoResult(
                UserInfoFailureCodes.InvalidResponse,
                "The claims of the UserInfo response are not a JSON object with a string 'sub'."
            );

        // OpenID Connect Core 1.0 §5.3.2: a response about another subject must not be used.
        var actualSubject = sub.GetString();
        if (!string.Equals(actualSubject, request.ExpectedSubject, StringComparison.Ordinal))
            return new UserInfoResult(
                UserInfoFailureCodes.SubjectMismatch,
                "The UserInfo response is about another subject than the ID token."
            );

        // A provider must not label UserInfo claims with another issuer, which the claims identity would adopt.
        if (claimSet.TryGetProperty(JoseClaimNames.Payload.Iss, out var iss))
        {
            if (iss.ValueKind != JsonValueKind.String)
                return new UserInfoResult(UserInfoFailureCodes.InvalidIssuer, IssuerMismatch);

            var issValue = iss.GetString();
            if (!string.Equals(issValue, metadata.Issuer, StringComparison.Ordinal))
                return new UserInfoResult(UserInfoFailureCodes.InvalidIssuer, IssuerMismatch);
        }

        var identity = ClaimsIdentityFactory.CreateClaimsIdentity(
            claimSet,
            AuthenticationType,
            JoseClaimNames.Payload.Name,
            JoseClaimNames.Payload.Role,
            metadata.Issuer
        );
        return new UserInfoResult(claimSet, identity);
    }
}
