// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NCode.Buffers;
using NCode.Identity.OpenId.Authentication.Auditing;
using NCode.Identity.OpenId.Authentication.Endpoints;
using NCode.Identity.OpenId.Authentication.Logging;
using NCode.Identity.OpenId.Authentication.Settings;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Settings;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.Json;
using NCode.Jwt.Validation;

namespace NCode.Identity.OpenId.Authentication.Clients.Handlers;

/// <summary>
/// Provides a common base for the JWT-bearer client-authentication handlers (<c>private_key_jwt</c> and
/// <c>client_secret_jwt</c>) defined by OpenID Connect Core §9 and
/// <see href="https://datatracker.ietf.org/doc/html/rfc7523">RFC 7523</see>. The client presents a signed JWT
/// (<c>client_assertion</c>) whose <c>iss</c> and <c>sub</c> both equal the <c>client_id</c>; the handler verifies the
/// signature against the client's registered keys, enforces the audience/lifetime/single-use rules, and promotes the
/// client to a confidential client on success. The two concrete handlers differ only in the signing-key family they
/// own (asymmetric for <c>private_key_jwt</c>, symmetric for <c>client_secret_jwt</c>), selected from the assertion's
/// <c>alg</c> header so each assertion is handled exactly once; the handler that owns it authenticates only a client
/// registered for its method.
/// </summary>
internal abstract class ClientAssertionClientAuthenticationHandler(
    IOpenIdClientResolver clientResolver,
    IOpenIdClientFactory clientFactory,
    IAuditEventRecorder auditEventRecorder,
    IClientAuthenticationAttemptLimiter attemptLimiter,
    ILogger logger,
    IJwtValidator jwtValidator,
    IAlgorithmCollectionProvider algorithmCollectionProvider,
    IClientAssertionReplayCache replayCache,
    IClientKeyResolver clientKeyResolver,
    ISecurityProfileCatalog securityProfileCatalog
)
    : CommonClientAuthenticationHandler(
        clientResolver,
        clientFactory,
        auditEventRecorder,
        attemptLimiter,
        logger
    )
{
    private const int JwsSegmentCount = 3;

    private IJwtValidator JwtValidator { get; } = jwtValidator;
    private IAlgorithmCollectionProvider AlgorithmCollectionProvider { get; } =
        algorithmCollectionProvider;
    private IClientAssertionReplayCache ReplayCache { get; } = replayCache;
    private IClientKeyResolver ClientKeyResolver { get; } = clientKeyResolver;
    private ISecurityProfileCatalog SecurityProfileCatalog { get; } = securityProfileCatalog;

    /// <summary>
    /// When the assertion's signing <paramref name="algorithm"/> belongs to this handler's key family, returns
    /// <see langword="true"/> so this handler owns the assertion; otherwise <see langword="false"/> to defer to the
    /// sibling handler.
    /// </summary>
    protected abstract bool OwnsAlgorithm(SignatureAlgorithm algorithm);

    /// <inheritdoc />
    public override async ValueTask<ClientAuthenticationResult> AuthenticateClientAsync(
        OpenIdContext openIdContext,
        CancellationToken cancellationToken
    )
    {
        var httpRequest = openIdContext.Http.Request;

        if (!HttpMethods.IsPost(httpRequest.Method) || !httpRequest.HasFormContentType)
            return ClientAuthenticationResult.Undefined;

        var form = await httpRequest.ReadFormAsync(cancellationToken);

        if (!form.TryGetValue(OpenIdProtocol.Parameters.ClientAssertion, out var assertionValues))
        {
            // No client_assertion present; this handler does not apply.
            return ClientAuthenticationResult.Undefined;
        }

        var assertion = assertionValues.ToString();
        if (string.IsNullOrEmpty(assertion))
        {
            // No client_assertion present; this handler does not apply.
            return ClientAuthenticationResult.Undefined;
        }

        var assertionType = form.TryGetValue(
            OpenIdProtocol.Parameters.ClientAssertionType,
            out var assertionTypeValues
        )
            ? assertionTypeValues.ToString()
            : string.Empty;

        if (
            !string.Equals(
                assertionType,
                OpenIdProtocol.ClientAssertionTypes.JwtBearer,
                StringComparison.Ordinal
            )
        )
        {
            // The assertion is not a JWT-bearer assertion; this handler does not apply.
            return ClientAuthenticationResult.Undefined;
        }

        if (!TryDecodeHeaderAndPayload(assertion, out var header, out var payload))
            return ClientAuthenticationResult.Undefined;

        // The 'alg' header selects which handler owns the assertion and is never 'none' (RFC 7518 §3.6).
        if (
            !header.TryGetPropertyValue<string>(JoseClaimNames.Header.Alg, out var alg)
            || string.IsNullOrEmpty(alg)
            || string.Equals(alg, AlgorithmCodes.DigitalSignature.None, StringComparison.Ordinal)
            || !AlgorithmCollectionProvider.Collection.TryGetSignatureAlgorithm(
                alg,
                out var signatureAlgorithm
            )
            || !OwnsAlgorithm(signatureAlgorithm)
        )
        {
            // Unknown, 'none', or a different key family; let the sibling handler (or none) own it.
            return ClientAuthenticationResult.Undefined;
        }

        // From here the assertion is owned by this handler: any failure is a conclusive invalid_client.
        return await AuthenticateAssertionAsync(
            openIdContext,
            assertion,
            alg,
            payload,
            cancellationToken
        );
    }

    private async ValueTask<ClientAuthenticationResult> AuthenticateAssertionAsync(
        OpenIdContext openIdContext,
        string assertion,
        string alg,
        JsonElement unverifiedPayload,
        CancellationToken cancellationToken
    )
    {
        // OpenID Connect Core §9 requires iss == sub == client_id. The client id is read from the (as-yet-unverified)
        // payload only to locate the client's keys; the signature is verified against those keys below.
        if (
            !unverifiedPayload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Iss, out var iss)
            || !unverifiedPayload.TryGetPropertyValue<string>(
                JoseClaimNames.Payload.Sub,
                out var sub
            )
            || string.IsNullOrEmpty(iss)
            || string.IsNullOrEmpty(sub)
            || !string.Equals(iss, sub, StringComparison.Ordinal)
        )
        {
            // An assertion that names no client_id is still a failed attempt from its remote address. See ADR-1399.
            var refusal = await RejectIfAttemptLimitedAsync(
                openIdContext,
                clientId: null,
                cancellationToken
            );
            if (refusal is { } refused)
                return refused;

            return await FailAsync(
                openIdContext,
                clientId: null,
                "assertion_iss_sub_mismatch",
                cancellationToken
            );
        }

        var clientId = sub;

        var resolution = await ResolveClientAsync(openIdContext, clientId, cancellationToken);
        if (!resolution.HasClient)
            return resolution;

        var publicClient = resolution.Client;

        var rejection = await RejectUnlessRegisteredAsync(
            openIdContext,
            publicClient,
            cancellationToken
        );
        if (rejection is { } rejected)
            return rejected;

        // The client's effective settings carry the platform's, team's and tenant's lists and the ceiling of every
        // security profile the client is under (ADR-1148). At this trust boundary an unset list permits nothing, and a
        // set list, even an empty one, permits only what it names (ADR-1155). The algorithm is checked here to report
        // it precisely, and the validator checks it again before verifying the signature.
        // See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
        var permittedAlgorithms = publicClient.Settings.GetPermittedAlgorithms(
            OpenIdSettingKeys.TokenEndpointAuthSigningAlgValuesSupported
        );
        if (!permittedAlgorithms.Contains(alg, StringComparer.Ordinal))
        {
            return await FailAsync(
                openIdContext,
                clientId,
                "assertion_alg_not_supported",
                cancellationToken
            );
        }

        var validAudiences = GetValidAudiences(openIdContext);

        // Honor the client's effective clock_skew setting (the FAPI 2.0 profile tightens this to ≤ 60s via the
        // merge-lattice ceiling); without this the JWT validator would fall back to its 5-minute default.
        var clockSkew = publicClient.Settings.GetValue(OpenIdSettingKeys.ClockSkew);

        // RFC 7523 §3 lets the server reject an assertion valid unreasonably far into the future; the cap also bounds
        // how long its 'jti' occupies the replay cache.
        var maxLifetime = publicClient.Settings.GetValue(
            OpenIdSettingKeys.ClientAssertionMaxLifetime
        );

        // The effective key set includes keys resolved at runtime from the client's jwks_uri (when configured).
        var validationKeys = await ClientKeyResolver.ResolveSecretKeysAsync(
            publicClient,
            cancellationToken
        );

        JwtValidationResult result;
        try
        {
            var parameters = new JwtValidationParameters
            {
                ClockSkew = clockSkew,
                ValidSignatureAlgorithms = permittedAlgorithms,
            }
                .UseValidationKeys(validationKeys)
                .ValidateIssuer(clientId)
                .ValidateClaim(
                    JoseClaimNames.Payload.Sub,
                    usePayload: true,
                    allowCollection: false,
                    [clientId]
                )
                .ValidateAudience(validAudiences)
                .ValidateCertificateLifeTime()
                .ValidateTokenLifeTime(options =>
                {
                    options.RequireExpirationTime = true;
                    options.MaxLifetime = maxLifetime;
                });

            result = await JwtValidator.ValidateAsync(assertion, parameters, cancellationToken);

            if (!result.IsValid)
                ExceptionDispatchInfo.Throw(result.Exception);

            // Apply any security-profile client-authentication requirements (e.g. FAPI's issuer-only assertion
            // audience). A requirement throws to reject, which the catch below surfaces as an invalid-client failure.
            var profileContext = new ClientAuthenticationProfileContext(
                openIdContext,
                publicClient,
                result.DecodedJwt.Payload
            );
            await SecurityProfileCatalog.EvaluateRequirementsAsync(
                publicClient.Settings,
                profileContext,
                cancellationToken
            );
        }
        catch (Exception exception)
        {
            Logger.ClientAssertionInvalid(clientId, exception);
            return await FailAsync(openIdContext, clientId, "assertion_invalid", cancellationToken);
        }

        var validatedPayload = result.DecodedJwt.Payload;

        // A 'jti' plus an 'exp' are required so the assertion can be rejected on replay (RFC 7523 §3).
        if (
            !validatedPayload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Jti, out var jti)
            || string.IsNullOrEmpty(jti)
            || !validatedPayload.TryGetPropertyNumericDate(
                JoseClaimNames.Payload.Exp,
                out var expiresAt
            )
        )
        {
            return await FailAsync(
                openIdContext,
                clientId,
                "assertion_missing_jti_or_exp",
                cancellationToken
            );
        }

        // Retain the replay record until the assertion can no longer be accepted ('exp' plus the clock skew), saturating
        // rather than overflowing at the edge of the representable range.
        var retentionMargin = clockSkew > TimeSpan.Zero ? clockSkew : TimeSpan.Zero;
        var expiresWhen =
            expiresAt > DateTimeOffset.MaxValue - retentionMargin
                ? DateTimeOffset.MaxValue
                : expiresAt + retentionMargin;

        var recorded = await ReplayCache.TryRecordAsync(
            openIdContext,
            clientId,
            jti,
            expiresWhen,
            cancellationToken
        );
        if (!recorded)
        {
            Logger.ClientAssertionReplayed(clientId);
            return await FailAsync(
                openIdContext,
                clientId,
                "assertion_replayed",
                cancellationToken
            );
        }

        var confidentialClient = await ClientFactory.CreateConfidentialClientAsync(
            openIdContext,
            publicClient,
            AuthenticationMethod,
            result.DecodedJwt.SigningKey.KeyId,
            confirmation: null,
            cancellationToken
        );

        return new ClientAuthenticationResult(confidentialClient);
    }

    private static IReadOnlyCollection<string> GetValidAudiences(OpenIdContext openIdContext)
    {
        // OpenID Connect Core §9 accepts either the issuer identifier or the URL of the endpoint receiving the request;
        // a security profile may further restrict this (see IClientAuthenticationProfileRequirement). The endpoint's URL
        // is one the tenant publishes, never one built from the request's Host (ADR-1365).
        return [openIdContext.Tenant.Issuer, .. TenantRequestUri.GetPublishedUris(openIdContext)];
    }

    private static bool TryDecodeHeaderAndPayload(
        string assertion,
        out JsonElement header,
        out JsonElement payload
    )
    {
        header = default;
        payload = default;

        // A client assertion is a compact JWS: header.payload.signature (RFC 7515 §7.1); the spare slot catches extra
        // segments.
        var assertionSpan = assertion.AsSpan();
        Span<Range> ranges = stackalloc Range[JwsSegmentCount + 1];
        var segmentCount = assertionSpan.Split(ranges, '.');

        return segmentCount == JwsSegmentCount
            && TryDecodeObject(assertionSpan[ranges[0]], out header)
            && TryDecodeObject(assertionSpan[ranges[1]], out payload);
    }

    private static bool TryDecodeObject(ReadOnlySpan<char> encoded, out JsonElement element)
    {
        element = default;
        try
        {
            using var lease = BinaryTextEncoding.RentDecoded(
                encoded,
                BinaryTextFormat.Base64UrlStrict,
                isSensitive: false,
                out Span<byte> utf8Json
            );
            element = JsonElement.Parse(utf8Json);
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return false;
        }

        // The NCode.Jose.Json property readers throw on anything but a JSON object.
        return element.ValueKind == JsonValueKind.Object;
    }
}
