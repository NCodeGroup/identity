// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.BackchannelAuthentication.Commands;
using NCode.Identity.OpenId.Authentication.Endpoints.BackchannelAuthentication.Messages;
using NCode.Identity.OpenId.Authentication.Logging;
using NCode.Identity.OpenId.Authentication.Settings;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Settings;
using NCode.Jose;
using NCode.Jwt.Validation;
using NCode.Mediator;

namespace NCode.Identity.OpenId.Authentication.Endpoints.BackchannelAuthentication.Handlers;

/// <summary>
/// Provides a default implementation of the <see cref="LoadBackchannelAuthenticationRequestCommand"/> handler. When the
/// client sends a signed <c>request</c> JWT (OpenID Connect CIBA §7.1.1), it validates the JWT against the client's keys
/// and uses its claims as the authoritative request; otherwise the form-based request is returned as-is. The JWT must
/// carry an asymmetric signature the client's effective settings permit, and is never encrypted: CIBA defines no
/// encrypted authentication request.
/// </summary>
// See ADR-1155.
internal class DefaultLoadBackchannelAuthenticationRequestHandler(
    ILogger<DefaultLoadBackchannelAuthenticationRequestHandler> logger,
    IJwtValidator jwtValidator,
    IClientKeyResolver clientKeyResolver
)
    : ICommandResponseHandler<
        LoadBackchannelAuthenticationRequestCommand,
        IBackchannelAuthenticationRequest
    >
{
    private ILogger<DefaultLoadBackchannelAuthenticationRequestHandler> Logger { get; } = logger;
    private IJwtValidator JwtValidator { get; } = jwtValidator;
    private IClientKeyResolver ClientKeyResolver { get; } = clientKeyResolver;

    /// <inheritdoc />
    public async ValueTask<IBackchannelAuthenticationRequest> HandleAsync(
        LoadBackchannelAuthenticationRequestCommand command,
        CancellationToken cancellationToken
    )
    {
        var (openIdContext, openIdClient, request) = command;

        var requestJwt = request.RequestJwt;
        if (string.IsNullOrEmpty(requestJwt))
            return request;

        var openIdEnvironment = openIdContext.Environment;
        var errorFactory = openIdEnvironment.ErrorFactory;
        const string errorCode = OpenIdProtocol.ErrorCodes.InvalidRequestJwt;

        JsonElement jwtPayload;
        try
        {
            var validationKeys = await ClientKeyResolver.ResolveSecretKeysAsync(
                openIdClient,
                cancellationToken
            );

            // No decryption keys are given, so an encrypted request is rejected; the signature algorithm is one the
            // client's effective settings permit, checked before the signature is verified.
            // See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
            var settings = openIdClient.Settings;
            var parameters = new JwtValidationParameters
            {
                // Honor the client's effective clock_skew setting, as the authorization endpoint's request objects do;
                // without it the JWT validator would fall back to its 5-minute default.
                ClockSkew = settings.GetValue(OpenIdSettingKeys.ClockSkew),
                ValidSignatureAlgorithms = settings.GetPermittedAlgorithms(
                    OpenIdSettingKeys.BackchannelAuthenticationRequestSigningAlgValuesSupported
                ),
            }
                .UseValidationKeys(validationKeys)
                .ValidateIssuer(openIdClient.ClientId)
                .ValidateAudience(openIdContext.Tenant.Issuer)
                .ValidateCertificateLifeTime()
                .ValidateTokenLifeTime(options =>
                {
                    // CIBA Core 1.0 §7.1.1: a signed authentication request carries 'iat', 'nbf', and 'exp', and is
                    // valid for a bounded time like any request object (ADR-1187).
                    options.RequireExpirationTime = true;
                    options.RequireIssuedAt = true;
                    options.RequireNotBefore = true;
                    options.MaxLifetime = settings.GetValue(
                        OpenIdSettingKeys.RequestObjectMaxLifetime
                    );
                })
                .RequireAssertion(
                    static (context, _) =>
                    {
                        var isValid = false;
                        if (
                            context.DecodedJwt.Payload.TryGetProperty(
                                JoseClaimNames.Payload.Jti,
                                out var jti
                            )
                            && jti.ValueKind == JsonValueKind.String
                        )
                        {
                            var jtiValue = jti.GetString();
                            isValid = !string.IsNullOrEmpty(jtiValue);
                        }

                        return ValueTask.FromResult(isValid);
                    }
                );

            var result = await JwtValidator.ValidateAsync(
                requestJwt,
                parameters,
                cancellationToken
            );

            if (!result.IsValid)
            {
                ExceptionDispatchInfo.Throw(result.Exception);
            }

            jwtPayload = result.DecodedJwt.Payload;
        }
        catch (Exception exception)
        {
            Logger.FailedToDecodeJwt(exception);
            throw errorFactory.FailedToDecodeJwt(errorCode).WithException(exception).AsException();
        }

        BackchannelAuthenticationRequest requestObject;
        try
        {
            requestObject =
                jwtPayload.Deserialize<BackchannelAuthenticationRequest>(
                    openIdEnvironment.JsonSerializerOptions
                ) ?? throw new InvalidOperationException("JSON deserialization returned null.");
        }
        catch (Exception exception)
        {
            Logger.FailedToDeserializeJson(exception);
            throw errorFactory
                .FailedToDeserializeJson(errorCode)
                .WithException(exception)
                .AsException();
        }

        // A nested request object is not permitted (OpenID Connect CIBA §7.1.1).
        if (!string.IsNullOrEmpty(requestObject.RequestJwt))
        {
            throw errorFactory
                .InvalidRequest(
                    "The 'request' parameter must not be present within the request object.",
                    errorCode
                )
                .AsException();
        }

        return requestObject;
    }
}
