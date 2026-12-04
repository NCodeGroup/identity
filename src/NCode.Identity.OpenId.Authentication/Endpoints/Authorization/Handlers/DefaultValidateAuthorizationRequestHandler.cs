// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using Microsoft.AspNetCore.Http;
using NCode.Buffers;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Commands;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Messages;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Results;
using NCode.Identity.OpenId.Authentication.Pkce;
using NCode.Identity.OpenId.Authentication.ResourceServers;
using NCode.Identity.OpenId.Connections;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.Settings;
using NCode.Mediator;

namespace NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Handlers;

/// <summary>
/// Provides a default implementation of a handler for the <see cref="ValidateAuthorizationRequestCommand"/> message.
/// </summary>
internal class DefaultValidateAuthorizationRequestHandler(
    IClientScopeService clientScopeService,
    ISecurityProfileCatalog securityProfileCatalog,
    IConnectionResolver connectionResolver
) : ICommandHandler<ValidateAuthorizationRequestCommand>, ISupportMediatorPriority
{
    private const int Sha256ThumbprintLength = 43;

    private IClientScopeService ClientScopeService { get; } = clientScopeService;
    private ISecurityProfileCatalog SecurityProfileCatalog { get; } = securityProfileCatalog;
    private IConnectionResolver ConnectionResolver { get; } = connectionResolver;

    /// <inheritdoc />
    public int MediatorPriority => DefaultMediatorPriorities.High;

    /// <inheritdoc />
    public async ValueTask HandleAsync(
        ValidateAuthorizationRequestCommand command,
        CancellationToken cancellationToken
    )
    {
        var (openIdContext, openIdClient, authorizationRequest, delivery) = command;

        var openIdEnvironment = openIdContext.Environment;

        var requestMessage = authorizationRequest.OriginalRequestMessage;
        var requestObject = authorizationRequest.OriginalRequestObject;

        if (requestObject != null)
            ValidateRequestObject(openIdClient, requestMessage, requestObject);

        ValidateRequiredParameters(openIdContext, authorizationRequest);

        ValidateRequest(openIdContext, openIdClient, authorizationRequest, delivery);

        // Apply any security-profile authorization-request requirements (e.g. FAPI's confidential-client rule).
        var profileContext = new AuthorizationRequestProfileContext(
            openIdContext,
            openIdClient,
            authorizationRequest,
            delivery
        );
        await SecurityProfileCatalog.EvaluateRequirementsAsync(
            openIdClient.Settings,
            profileContext,
            cancellationToken
        );

        await ValidateRequestedConnectionAsync(
            openIdContext,
            openIdClient,
            authorizationRequest,
            cancellationToken
        );

        // A requested scope must be permitted by the client's grants (ADR-1026).
        var allowedScopes = await ClientScopeService.GetAllowedScopesAsync(
            openIdContext.Tenant.TenantId,
            openIdClient.ClientId,
            cancellationToken
        );
        if (authorizationRequest.Scopes.Except(allowedScopes).Any())
            throw openIdEnvironment.ErrorFactory.InvalidScope().AsException();

        // RFC 8707: each requested resource indicator must be a known, enabled resource server (audience).
        if (authorizationRequest.Resources.Count > 0)
        {
            var enabledResourceServers =
                await ClientScopeService.GetEnabledResourceServerIdentifiersAsync(
                    openIdContext.Tenant.TenantId,
                    cancellationToken
                );
            if (authorizationRequest.Resources.Except(enabledResourceServers).Any())
                throw openIdEnvironment
                    .ErrorFactory.InvalidTarget(
                        "One or more requested resource indicators are unknown or disabled."
                    )
                    .AsException();
        }
    }

    /// <summary>
    /// Validates the requested connection. A requested connection (the <c>connection</c> parameter, else the first
    /// <c>idp:</c> <c>acr_values</c> value) must name an enabled connection that the client's
    /// <c>allowed_connections</c> allows; a request that names none is not checked.
    /// </summary>
    /// <param name="openIdContext">The <see cref="OpenIdContext"/> of the request.</param>
    /// <param name="openIdClient">The <see cref="OpenIdClient"/> whose settings select the connection.</param>
    /// <param name="authorizationRequest">The authorization request that may name a connection.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    private async ValueTask ValidateRequestedConnectionAsync(
        OpenIdContext openIdContext,
        OpenIdClient openIdClient,
        IAuthorizationRequest authorizationRequest,
        CancellationToken cancellationToken
    )
    {
        var requestedName = ConnectionRequests.GetRequestedName(
            authorizationRequest.Connection,
            authorizationRequest.AcrValues
        );
        if (requestedName is null)
            return;

        var selection = await ConnectionResolver.SelectAsync(
            openIdContext,
            openIdClient.Settings,
            requestedName,
            cancellationToken
        );
        if (selection.ErrorDescription is { } errorDescription)
            throw openIdContext.ErrorFactory.InvalidRequest(errorDescription).AsException();
    }

    // The effective request carries response_type and redirect_uri: the request object's values when there is one
    // (RFC 9101 §6.3), which may be its only copy, as in a pushed request whose body is only the object and client
    // authentication (RFC 9126 §3).
    [AssertionMethod]
    private static void ValidateRequiredParameters(
        OpenIdContext openIdContext,
        IAuthorizationRequest authorizationRequest
    )
    {
        var errorFactory = openIdContext.ErrorFactory;

        if (authorizationRequest.ResponseTypes.Count == 0)
            throw errorFactory
                .MissingParameter(OpenIdProtocol.Parameters.ResponseType)
                .AsException();

        // ValidateRequestObject already requires the object's redirect_uri.
        if (
            authorizationRequest.OriginalRequestObject is null
            && authorizationRequest.OriginalRequestMessage.RedirectUri is null
        )
            throw errorFactory
                .MissingParameter(OpenIdProtocol.Parameters.RedirectUri)
                .AsException();
    }

    [AssertionMethod]
    internal static void ValidateRequestObject(
        OpenIdClient openIdClient,
        IAuthorizationRequestMessage requestMessage,
        IAuthorizationRequestObject requestObject
    )
    {
        var errorFactory = requestMessage.OpenIdEnvironment.ErrorFactory;

        var errorCode =
            requestObject.RequestObjectSource == RequestObjectSource.Remote
                ? OpenIdProtocol.ErrorCodes.InvalidRequestUri
                : OpenIdProtocol.ErrorCodes.InvalidRequestJwt;

        /*
         * request and request_uri parameters MUST NOT be included in Request Objects.
         */

        if (requestObject.Parameters.Contains(OpenIdProtocol.Parameters.Request))
            throw errorFactory
                .InvalidRequest(
                    "The JWT request object must not contain the 'request' parameter.",
                    errorCode
                )
                .AsException();

        if (requestObject.Parameters.Contains(OpenIdProtocol.Parameters.RequestUri))
            throw errorFactory
                .InvalidRequest(
                    "The JWT request object must not contain the 'request_uri' parameter.",
                    errorCode
                )
                .AsException();

        // The parameters a request object must carry, and how an outer copy of each relates to them, are declared in one
        // table (RFC 9101 §5, §6.3; ADR-1202).
        RequestObjectParameterPolicy.Validate(
            errorFactory,
            errorCode,
            requestMessage,
            requestObject
        );

        // The object's client_id must name the client the request was identified or authenticated as (RFC 9101 §5).
        if (!string.Equals(requestObject.ClientId, openIdClient.ClientId, StringComparison.Ordinal))
            throw errorFactory
                .InvalidRequest(
                    "The 'client_id' parameter in the JWT request object must name the requesting client.",
                    errorCode
                )
                .AsException();
    }

    [AssertionMethod]
    private static void ValidateRequest(
        OpenIdContext openIdContext,
        OpenIdClient openIdClient,
        IAuthorizationRequest request,
        AuthorizationResponseDelivery delivery
    )
    {
        var errorFactory = openIdContext.ErrorFactory;
        var settings = openIdClient.Settings;

        ValidateProtocolRules(errorFactory, request, delivery);
        ValidateConfiguredConstraints(errorFactory, settings, request);
        ValidateResponseType(openIdContext, openIdClient, request);
        ValidateCodeChallenge(errorFactory, openIdClient, request);
        ValidateSupportedValues(errorFactory, settings, request);
    }

    [AssertionMethod]
    private static void ValidateProtocolRules(
        IOpenIdErrorFactory errorFactory,
        IAuthorizationRequest request,
        AuthorizationResponseDelivery delivery
    )
    {
        var requestedScopes = request.Scopes;
        var hasOpenIdScope = requestedScopes.Contains(OpenIdProtocol.ScopeTypes.OpenId);

        // A response type that includes 'id_token' or 'token' returns a token from the authorization endpoint (the
        // implicit and hybrid flows).
        var returnsTokens = ResponseTypeValues.ReturnsTokens(request.ResponseTypes);

        if (requestedScopes.Count == 0)
            throw errorFactory.MissingParameter(OpenIdProtocol.Parameters.Scope).AsException();

        if (request.ResponseTypes.Count == 0)
            throw errorFactory
                .MissingParameter(OpenIdProtocol.Parameters.ResponseType)
                .AsException();

        if (
            request.ResponseTypes.Contains(OpenIdProtocol.ResponseTypes.IdToken)
            && string.IsNullOrEmpty(request.Nonce)
        )
            throw errorFactory.MissingParameter(OpenIdProtocol.Parameters.Nonce).AsException();

        if (request.ResponseTypes.Contains(OpenIdProtocol.ResponseTypes.IdToken) && !hasOpenIdScope)
            throw errorFactory
                .InvalidRequest("The 'openid' scope is required when requesting id tokens.")
                .AsException();

        // A token never travels in a query string (OAuth 2.0 Multiple Response Type Encoding Practices §2.1), not even
        // inside a JWT-secured authorization response (JARM §2.3.1).
        if (returnsTokens && delivery.ResponseModeHandler.DeliversInQuery)
            throw errorFactory
                .InvalidRequest(
                    $"The '{delivery.ResponseModeHandler.ResponseMode}' response mode must not be used with a response type that returns a token or an ID token."
                )
                .AsException();

        if (request.PromptTypes.Count > 1)
        {
            if (request.PromptTypes.Contains(OpenIdProtocol.PromptTypes.None))
                throw errorFactory
                    .InvalidRequest("The 'none' prompt must not be combined with other values.")
                    .AsException();

            if (request.PromptTypes.Contains(OpenIdProtocol.PromptTypes.CreateAccount))
                throw errorFactory
                    .InvalidRequest("The 'create' prompt must not be combined with other values.")
                    .AsException();
        }

        var hasNonce = !string.IsNullOrEmpty(request.Nonce);
        if (hasOpenIdScope && !hasNonce && returnsTokens)
            throw errorFactory
                .InvalidRequest(
                    "The nonce parameter is required when using the implicit or hybrid flows for openid requests."
                )
                .AsException();
    }

    [AssertionMethod]
    internal static void ValidateConfiguredConstraints(
        IOpenIdErrorFactory errorFactory,
        IReadOnlySettingCollection settings,
        IAuthorizationRequest request
    )
    {
        if (
            request.OriginalRequestObject is null
            && settings.GetValue(OpenIdSettingKeys.RequireRequestObject)
        )
            throw errorFactory
                .InvalidRequest(
                    "The configuration requires the use of either request or request_uri parameters."
                )
                .AsException();

        // dpop_jkt (RFC 9449 §10): a base64url-encoded SHA-256 JWK thumbprint (RFC 7638), i.e. exactly 32 bytes, which
        // is 43 characters of unpadded base64url.
        var dpopJkt = request.DPoPJwkThumbprint;
        if (!string.IsNullOrEmpty(dpopJkt))
        {
            if (
                dpopJkt.Length != Sha256ThumbprintLength
                || !BinaryTextEncoding.IsValid(dpopJkt, BinaryTextFormat.Base64UrlStrict)
            )
                throw errorFactory
                    .InvalidRequest(
                        "The 'dpop_jkt' parameter is not a valid base64url-encoded SHA-256 thumbprint."
                    )
                    .AsException();
        }
    }

    /// <summary>
    /// Validates the requested response type. A response type is supported where it is listed, as a whole value, in
    /// <c>response_types_supported</c> and every grant type it uses is listed in <c>grant_types_supported</c> (OpenID
    /// Connect Dynamic Client Registration 1.0 §2); an unset list is unrestricted. A response type the tenant does not
    /// support is rejected with <c>unsupported_response_type</c>, and one the tenant supports but the client may not
    /// use with <c>unauthorized_client</c> (RFC 6749 §4.1.2.1). This is the only control over the tokens the
    /// authorization endpoint returns: a tenant or client forbids an access token there by listing no response type
    /// that includes <c>token</c>.
    /// </summary>
    /// <param name="openIdContext">The <see cref="OpenIdContext"/> whose tenant's settings define what the server
    /// supports.</param>
    /// <param name="openIdClient">The <see cref="OpenIdClient"/> whose settings define what the client may use.</param>
    /// <param name="request">The authorization request to validate.</param>
    // See ADR-1141.
    [AssertionMethod]
    internal static void ValidateResponseType(
        OpenIdContext openIdContext,
        OpenIdClient openIdClient,
        IAuthorizationRequest request
    )
    {
        var errorFactory = openIdContext.ErrorFactory;
        var tenantSettings = openIdContext.Tenant.SettingsProvider.Collection;

        var responseTypes = request.ResponseTypes;
        var responseType = ResponseTypeValues.Canonicalize(responseTypes);
        var grantTypes = ResponseTypeValues.GetGrantTypes(responseTypes);

        if (!SupportsResponseType(tenantSettings, responseType, grantTypes))
            throw errorFactory
                .UnsupportedResponseType($"The response type '{responseType}' is not supported.")
                .AsException();

        if (!SupportsResponseType(openIdClient.Settings, responseType, grantTypes))
            throw errorFactory
                .UnauthorizedClient(
                    $"The client is not authorized to use the response type '{responseType}'."
                )
                .AsException();
    }

    private static bool SupportsResponseType(
        IReadOnlySettingCollection settings,
        string responseType,
        IReadOnlyList<string> grantTypes
    )
    {
        if (
            settings.TryGetValue(
                OpenIdSettingKeys.ResponseTypesSupported,
                out var responseTypesSupported
            ) && !responseTypesSupported.Contains(responseType, StringComparer.Ordinal)
        )
            return false;

        return !settings.TryGetValue(
                OpenIdSettingKeys.GrantTypesSupported,
                out var grantTypesSupported
            )
            || grantTypes.All(grantType =>
                grantTypesSupported.Contains(grantType, StringComparer.Ordinal)
            );
    }

    /// <summary>
    /// Validates the PKCE parameters (RFC 7636). A request whose response type issues an authorization code carries a
    /// <c>code_challenge</c> unless <see cref="CodeChallengeRequirement"/> exempts it. A <c>code_challenge</c> has the
    /// RFC 7636 syntax and names its <c>code_challenge_method</c>, which has no default, and the method must be one of
    /// the client's <c>code_challenge_methods_supported</c>. Each refusal is <c>invalid_request</c>
    /// (RFC 7636 §4.4.1).
    /// </summary>
    /// <param name="errorFactory">The <see cref="IOpenIdErrorFactory"/> that creates the refusal.</param>
    /// <param name="openIdClient">The <see cref="OpenIdClient"/> whose registration and settings decide the
    /// requirement.</param>
    /// <param name="request">The authorization request to validate.</param>
    // See ADR-1144.
    [AssertionMethod]
    internal static void ValidateCodeChallenge(
        IOpenIdErrorFactory errorFactory,
        OpenIdClient openIdClient,
        IAuthorizationRequest request
    )
    {
        var codeChallenge = request.CodeChallenge;
        if (string.IsNullOrEmpty(codeChallenge))
        {
            if (
                ResponseTypeValues.IssuesAuthorizationCode(request.ResponseTypes)
                && CodeChallengeRequirement.IsRequiredForAuthorization(openIdClient, request)
            )
                throw errorFactory
                    .MissingParameter(OpenIdProtocol.Parameters.CodeChallenge)
                    .AsException();

            return;
        }

        if (!PkceValueSyntax.IsWellFormed(codeChallenge))
            throw errorFactory
                .InvalidParameterValue(OpenIdProtocol.Parameters.CodeChallenge)
                .AsException();

        var codeChallengeMethod = request.CodeChallengeMethod;
        if (string.IsNullOrEmpty(codeChallengeMethod))
            throw errorFactory
                .MissingParameter(OpenIdProtocol.Parameters.CodeChallengeMethod)
                .AsException();

        var codeChallengeMethodsSupported = openIdClient.Settings.GetValue(
            OpenIdSettingKeys.CodeChallengeMethodsSupported
        );
        if (!codeChallengeMethodsSupported.Contains(codeChallengeMethod, StringComparer.Ordinal))
            throw errorFactory
                .NotSupported(OpenIdProtocol.Parameters.CodeChallengeMethod)
                .AsException();
    }

    [AssertionMethod]
    internal static void ValidateSupportedValues(
        IOpenIdErrorFactory errorFactory,
        IReadOnlySettingCollection settings,
        IAuthorizationRequest request
    )
    {
        // acr_values_supported
        if (settings.TryGetValue(OpenIdSettingKeys.AcrValuesSupported, out var acrValuesSupported))
        {
            var acrValues = request.AcrValues;
            if (acrValues.Count > 0 && acrValues.Except(acrValuesSupported).Any())
                throw errorFactory.NotSupported(OpenIdProtocol.Parameters.AcrValues).AsException();
        }

        // code_challenge_methods_supported is enforced by ValidateCodeChallenge

        // claims_locales_supported
        if (
            settings.TryGetValue(
                OpenIdSettingKeys.ClaimsLocalesSupported,
                out var claimsLocalesSupported
            )
        )
        {
            var claimsLocales = request.ClaimsLocales;
            if (claimsLocales.Count > 0 && claimsLocales.Except(claimsLocalesSupported).Any())
                throw errorFactory
                    .NotSupported(OpenIdProtocol.Parameters.ClaimsLocales)
                    .AsException();
        }

        // claims_parameter_supported
        if (
            settings.TryGetValue(
                OpenIdSettingKeys.ClaimsParameterSupported,
                out var claimsParameterSupported
            )
        )
        {
            var claimCount =
                (request.Claims?.UserInfo?.Count ?? 0) + (request.Claims?.IdToken?.Count ?? 0);
            if (claimCount > 0 && !claimsParameterSupported)
                throw errorFactory.NotSupported(OpenIdProtocol.Parameters.Claims).AsException();
        }

        // display_values_supported
        if (
            settings.TryGetValue(
                OpenIdSettingKeys.DisplayValuesSupported,
                out var displayValuesSupported
            )
        )
        {
            if (!displayValuesSupported.Contains(request.DisplayType))
                throw errorFactory.NotSupported(OpenIdProtocol.Parameters.Display).AsException();
        }

        // grant_types_supported and response_types_supported are enforced by ValidateResponseType

        // prompt_values_supported
        if (
            settings.TryGetValue(
                OpenIdSettingKeys.PromptValuesSupported,
                out var promptValuesSupported
            )
        )
        {
            /*
             * https://openid.net/specs/openid-connect-prompt-create-1_0.html#section-4.1
             *
             * If the OpenID Provider receives a prompt value that it does not support (not declared in the
             * prompt_values_supported metadata field) the OP SHOULD respond with an HTTP 400 (Bad Request)
             * status code and an error value of invalid_request. It is RECOMMENDED that the OP return an
             * error_description value identifying the invalid parameter value.
             */
            var invalidPromptValues = request.PromptTypes.Except(promptValuesSupported).ToList();
            if (invalidPromptValues.Count != 0)
            {
                var invalidPromptList = string.Join(", ", invalidPromptValues);
                throw errorFactory
                    .InvalidRequest(
                        $"The following prompt values are not supported: {invalidPromptList}"
                    )
                    .WithStatusCode(StatusCodes.Status400BadRequest)
                    .AsException();
            }
        }

        // response_modes_supported is enforced when the delivery is derived (IAuthorizationResponseDeliveryResolver)

        // scopes_supported is enforced in HandleAsync via IClientScopeService (ADR-1026), and so are the RFC 8707
        // resource indicators

        // ui_locales is a preference, so a locale outside ui_locales_supported never fails the request
        // (OpenID Connect Core 1.0 §3.1.2.1)
    }
}
