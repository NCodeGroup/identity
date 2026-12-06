// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NCode.Buffers;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Commands;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Messages;
using NCode.Identity.OpenId.Authentication.Logging;
using NCode.Identity.OpenId.Authentication.OutboundHttp;
using NCode.Identity.OpenId.Authentication.Settings;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Environments;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Messages;
using NCode.Identity.OpenId.Settings;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.Json;
using NCode.Jwt.Validation;
using NCode.Mediator;

namespace NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Handlers;

/// <summary>
/// Provides a default implementation of a handler for the <see cref="LoadAuthorizationRequestCommand"/> message. A
/// request object (<c>RFC 9101</c>) must be signed by the client — a JWS, or a JWS encrypted to the server's key — with
/// algorithms the client's effective settings permit, and is verified with the client's keys.
/// </summary>
internal class DefaultLoadAuthorizationRequestHandler(
    ILogger<DefaultLoadAuthorizationRequestHandler> logger,
    IJoseSerializer joseSerializer,
    IJwtValidator jwtValidator,
    IHttpClientFactory httpClientFactory,
    IOutboundHttpContentReader outboundHttpContentReader,
    IClientKeyResolver clientKeyResolver
) : ICommandResponseHandler<LoadAuthorizationRequestCommand, IAuthorizationRequest>
{
    private ILogger<DefaultLoadAuthorizationRequestHandler> Logger { get; } = logger;
    private IJoseSerializer JoseSerializer { get; } = joseSerializer;
    private IJwtValidator JwtValidator { get; } = jwtValidator;
    private IHttpClientFactory HttpClientFactory { get; } = httpClientFactory;
    private IOutboundHttpContentReader OutboundHttpContentReader { get; } =
        outboundHttpContentReader;
    private IClientKeyResolver ClientKeyResolver { get; } = clientKeyResolver;

    /// <inheritdoc />
    public async ValueTask<IAuthorizationRequest> HandleAsync(
        LoadAuthorizationRequestCommand command,
        CancellationToken cancellationToken
    )
    {
        var (openIdContext, openIdClient, openIdRequestValues) = command;

        var openIdEnvironment = openIdContext.Environment;

        // the following will parse string-values into strongly-typed parameters and may throw
        var requestMessage = AuthorizationRequestMessage.Load(
            openIdEnvironment,
            openIdRequestValues
        );
        requestMessage.AuthorizationSourceType = openIdRequestValues.SourceType;

        var requestObject = await LoadRequestObjectAsync(
            openIdContext,
            openIdClient,
            requestMessage,
            cancellationToken
        );

        const bool isContinuation = false;
        var authorizationRequest = new AuthorizationRequest(
            isContinuation,
            requestMessage,
            requestObject
        );

        return authorizationRequest;
    }

    private async ValueTask<IAuthorizationRequestObject?> LoadRequestObjectAsync(
        OpenIdContext openIdContext,
        OpenIdClient openIdClient,
        AuthorizationRequestMessage requestMessage,
        CancellationToken cancellationToken
    )
    {
        var openIdEnvironment = openIdContext.Environment;
        var errorFactory = openIdEnvironment.ErrorFactory;

        var requestJwt = requestMessage.RequestJwt;
        var requestUri = requestMessage.RequestUri;

        RequestObjectSource requestObjectSource;
        string errorCode;

        if (requestUri is not null)
        {
            if (!openIdClient.Settings.GetValue(OpenIdSettingKeys.RequestUriParameterSupported))
                throw errorFactory.RequestUriNotSupported().AsException();

            requestObjectSource = RequestObjectSource.Remote;
            errorCode = OpenIdProtocol.ErrorCodes.InvalidRequestUri;

            if (!string.IsNullOrEmpty(requestJwt))
                throw errorFactory
                    .InvalidRequest(
                        "Both the 'request' and 'request_uri' parameters cannot be present at the same time.",
                        errorCode
                    )
                    .AsException();

            requestJwt = await FetchRequestUriAsync(
                openIdEnvironment,
                openIdClient,
                requestUri,
                cancellationToken
            );
        }
        else if (!string.IsNullOrEmpty(requestJwt))
        {
            if (!openIdClient.Settings.GetValue(OpenIdSettingKeys.RequestParameterSupported))
                throw errorFactory.RequestParameterNotSupported().AsException();

            requestObjectSource = RequestObjectSource.Inline;
            errorCode = OpenIdProtocol.ErrorCodes.InvalidRequestJwt;
        }
        else
        {
            return null;
        }

        // OpenID Connect Core 1.0 §6.1: an OP that does not support unsigned request objects must answer exactly
        // 'request_not_supported' (not a generic 'invalid_request_object' decode error) for an 'alg':'none' request
        // object. The OP never accepts an unsigned request object, so detect the unsigned case up front and reject it
        // with the precise error the spec requires.
        // See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
        if (IsUnsignedRequestObject(requestJwt))
        {
            throw errorFactory
                .Create(OpenIdProtocol.ErrorCodes.RequestNotSupported)
                .WithDescription(
                    "The authorization server does not support unsigned ('alg':'none') request objects."
                )
                .AsException();
        }

        JsonElement jwtPayload;
        try
        {
            var settings = openIdClient.Settings;

            var validationKeys = await ClientKeyResolver.ResolveSecretKeysAsync(
                openIdClient,
                cancellationToken
            );

            // The client signs the request object with its own key and may encrypt it to the server's, so the signature
            // is verified with the client's keys and the encryption removed with the tenant's. The algorithms are those
            // the client's effective settings permit — which carry the tenant's lists and the ceiling of every security
            // profile the client selects — checked before any cryptographic operation; the server never accepts a
            // compressed request object (ADR-1155).
            // See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
            var parameters = new JwtValidationParameters
            {
                // Honor the client's effective clock_skew setting (the FAPI 2.0 profile tightens this to ≤ 60s via the
                // merge-lattice ceiling); without this the JWT validator would fall back to its 5-minute default.
                ClockSkew = settings.GetValue(OpenIdSettingKeys.ClockSkew),
                ValidSignatureAlgorithms = settings.GetPermittedAlgorithms(
                    OpenIdSettingKeys.RequestObjectSigningAlgValuesSupported
                ),
                ValidKeyManagementAlgorithms = settings.GetPermittedAlgorithms(
                    OpenIdSettingKeys.RequestObjectEncryptionAlgValuesSupported
                ),
                ValidContentEncryptionAlgorithms = settings.GetPermittedAlgorithms(
                    OpenIdSettingKeys.RequestObjectEncryptionEncValuesSupported
                ),
                ValidCompressionAlgorithms = [],
            }
                .UseValidationKeys(validationKeys)
                .UseDecryptionKeys(openIdContext.Tenant.SecretsProvider.Collection)
                .ValidateIssuer(openIdClient.ClientId)
                .ValidateCertificateLifeTime()
                .ValidateTokenLifeTime(options =>
                {
                    // A request object expires, and is valid for a bounded time from its earliest 'iat' or 'nbf', so a
                    // pre-generated one cannot be held for later use; FAPI also requires 'nbf' (ADR-1187).
                    options.RequireExpirationTime = true;
                    options.MaxLifetime = settings.GetValue(
                        OpenIdSettingKeys.RequestObjectMaxLifetime
                    );
                    options.RequireNotBefore = settings.GetValue(
                        OpenIdSettingKeys.RequestObjectNotBeforeRequired
                    );
                });

            // A request object is addressed to the authorization server: its 'aud' is the issuer unless the client's
            // settings name another audience (RFC 9101 §4, FAPI 2.0 Message Signing §5.3.1, ADR-1187).
            var expectedAudience = settings.GetValue(
                OpenIdSettingKeys.RequestObjectExpectedAudience
            );
            var hasNoExpectedAudience = string.IsNullOrEmpty(expectedAudience);
            parameters.ValidateAudience(
                hasNoExpectedAudience ? openIdContext.Tenant.Issuer : expectedAudience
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

        try
        {
            // this will deserialize the object using OpenIdMessageJsonConverter
            var requestObject = jwtPayload.Deserialize<AuthorizationRequestObject>(
                openIdEnvironment.JsonSerializerOptions
            );
            if (requestObject == null)
                throw new InvalidOperationException("JSON deserialization returned null.");

            // serialize like the request message beside it so the continuation payload keeps the type
            requestObject.SerializationFormat = SerializationFormat.Json;

            requestObject.RequestObjectSource = requestObjectSource;

            return requestObject;
        }
        catch (Exception exception)
        {
            Logger.FailedToDeserializeJson(exception);
            throw errorFactory
                .FailedToDeserializeJson(errorCode)
                .WithException(exception)
                .AsException();
        }
    }

    private bool IsUnsignedRequestObject(string requestJwt)
    {
        try
        {
            var joseToken = JoseSerializer.Parse(requestJwt);
            if (joseToken.ProtectionType != JoseProtectionTypes.Jws)
            {
                return false;
            }

            return joseToken.Header.TryGetPropertyValue<string>(
                    JoseClaimNames.Header.Alg,
                    out var alg
                )
                && string.Equals(
                    alg,
                    AlgorithmCodes.DigitalSignature.None,
                    StringComparison.OrdinalIgnoreCase
                );
        }
        catch (Exception)
        {
            // A malformed token is not the unsigned case; let the normal validation path report the decode failure as
            // 'invalid_request_object'.
            return false;
        }
    }

    private async ValueTask<string> FetchRequestUriAsync(
        OpenIdEnvironment openIdEnvironment,
        OpenIdClient openIdClient,
        Uri requestUri,
        CancellationToken cancellationToken
    )
    {
        var errorFactory = openIdEnvironment.ErrorFactory;
        var settings = openIdClient.Settings;

        // The OP fetches this client-supplied URL, so it must be https and (when configured) pass the host allow-list;
        // the always-on private/loopback/link-local address block in DefaultOutboundHttpForgeryGuard applies regardless.
        if (!string.Equals(requestUri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            throw errorFactory
                .InvalidRequestUri("The 'request_uri' must be an absolute https URI.")
                .AsException();

        if (
            settings.TryGetValue(OpenIdSettingKeys.RequestUriAllowedHosts, out var allowedHosts)
            && allowedHosts.Count > 0
            && !allowedHosts.Contains(requestUri.Host, StringComparer.OrdinalIgnoreCase)
        )
            throw errorFactory
                .InvalidRequestUri(
                    $"The 'request_uri' host '{requestUri.Host}' is not in the configured allow-list."
                )
                .AsException();

        var timeout = settings.GetValue(OpenIdSettingKeys.RequestUriFetchTimeout);
        var maxSizeBytes = settings.GetValue(OpenIdSettingKeys.RequestUriMaxSizeBytes);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout > TimeSpan.Zero)
            timeoutCts.CancelAfter(timeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);

        var openIdClientKey = new HttpRequestOptionsKey<OpenIdClient>("OpenIdClient");
        request.Options.Set(openIdClientKey, openIdClient);

        using var httpClient = HttpClientFactory.CreateClient(GuardedHttpClient.Name);
        using var buffer = BufferFactory.CreateContiguousBufferWriter(isSensitive: false);

        try
        {
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutCts.Token
            );
            if (response.StatusCode != HttpStatusCode.OK)
                throw errorFactory
                    .InvalidRequestUri(
                        $"The http status code of the response must be 200 OK. Received {(int)response.StatusCode} {response.StatusCode}."
                    )
                    .AsException();

            var contentType = response.Content.Headers.ContentType?.MediaType;
            var expectedContentType = settings.GetValue(
                OpenIdSettingKeys.RequestUriExpectedContentType
            );
            if (
                settings.GetValue(OpenIdSettingKeys.RequestUriRequireStrictContentType)
                && !string.Equals(contentType, expectedContentType, StringComparison.Ordinal)
            )
                throw errorFactory
                    .InvalidRequestUri(
                        $"The content type of the response must be '{expectedContentType}'. Received '{contentType}'."
                    )
                    .AsException();

            var readResult = await OutboundHttpContentReader.ReadCappedAsync(
                response,
                buffer,
                maxSizeBytes,
                timeoutCts.Token
            );
            if (readResult != OutboundHttpReadResult.Completed)
                throw errorFactory
                    .InvalidRequestUri(
                        "The 'request_uri' response exceeds the maximum allowed size."
                    )
                    .AsException();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Genuine caller cancellation (not the fetch timeout) propagates unchanged.
            throw;
        }
        catch (Exception exception)
            when (OutboundFetchFailureReasons.IsFetchFailure(exception, cancellationToken))
        {
            var timedOut = OutboundFetchFailureReasons.IsTimedOut(timeoutCts, cancellationToken);
            var uriForLog = OutboundUriRedaction.ForLog(requestUri);
            var reason = OutboundFetchFailureReasons.Classify(exception, timedOut);
            Logger.FailedToFetchRequestUri(uriForLog, reason, exception);
            throw errorFactory
                .InvalidRequestUri("Failed to fetch the request URI")
                .WithException(exception)
                .AsException();
        }

        try
        {
            return SecureEncoding.UTF8.GetString(buffer.WrittenSpan);
        }
        catch (DecoderFallbackException exception)
        {
            throw errorFactory
                .InvalidRequestUri("The 'request_uri' response is not valid UTF-8.")
                .WithException(exception)
                .AsException();
        }
    }
}
