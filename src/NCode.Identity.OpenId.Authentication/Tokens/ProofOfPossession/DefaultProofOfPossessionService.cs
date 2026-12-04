// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using NCode.Buffers;
using NCode.Identity.OpenId.Authentication.ClientCertificates;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints;
using NCode.Identity.OpenId.Authentication.Tokens.Models;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Exceptions;
using NCode.Identity.OpenId.Messages;
using NCode.Identity.OpenId.Settings;

namespace NCode.Identity.OpenId.Authentication.Tokens.ProofOfPossession;

/// <summary>
/// Provides the default implementation of the <see cref="IProofOfPossessionService"/> abstraction, binding issued
/// access tokens to a DPoP proof key (RFC 9449) and/or a mutual-TLS client certificate (RFC 8705).
/// </summary>
internal class DefaultProofOfPossessionService(
    IDPoPProofValidator dpopProofValidator,
    IClientCertificateResolver clientCertificateResolver,
    ISecurityProfileCatalog securityProfileCatalog
) : IProofOfPossessionService
{
    private IDPoPProofValidator DPoPProofValidator { get; } = dpopProofValidator;
    private IClientCertificateResolver ClientCertificateResolver { get; } =
        clientCertificateResolver;
    private ISecurityProfileCatalog SecurityProfileCatalog { get; } = securityProfileCatalog;

    /// <inheritdoc />
    public async ValueTask<ProofOfPossessionBinding> EvaluateTokenRequestAsync(
        OpenIdContext openIdContext,
        OpenIdClient openIdClient,
        CancellationToken cancellationToken
    )
    {
        var httpContext = openIdContext.Http;
        var errorFactory = openIdContext.ErrorFactory;
        var settings = openIdClient.Settings;

        var jwkThumbprint = await EvaluateDPoPAsync(
            openIdContext,
            openIdClient,
            httpContext,
            cancellationToken
        );

        var requireTlsClientCertificateBoundAccessTokens = settings.GetValue(
            OpenIdSettingKeys.RequireTlsClientCertificateBoundAccessTokens
        );
        var certificateThumbprint = await EvaluateMutualTlsAsync(
            openIdContext,
            requireTlsClientCertificateBoundAccessTokens,
            cancellationToken
        );

        var confirmation = new TokenConfirmation
        {
            JwkThumbprint = jwkThumbprint,
            X509CertificateSha256Thumbprint = certificateThumbprint,
        };

        // A client whose effective settings require a sender-constrained access token — set on the client, inherited
        // from its tenant, or the ceiling of a security profile it selects — is refused here, before its grant is spent.
        // Issuance checks the requirement again together with every targeted resource server's (ADR-1158).
        if (
            settings.GetValue(OpenIdSettingKeys.AccessTokenSenderConstraintRequired)
            && !confirmation.HasValue
        )
        {
            throw errorFactory
                .InvalidRequest(
                    "The client's access tokens must be sender-constrained; present a DPoP proof, or register the "
                        + "client for certificate-bound access tokens and present its certificate."
                )
                .AsException();
        }

        // Apply any other security-profile token-request requirements a registered profile composes.
        var profileContext = new TokenRequestProfileContext(
            openIdContext,
            openIdClient,
            confirmation
        );
        await SecurityProfileCatalog.EvaluateRequirementsAsync(
            settings,
            profileContext,
            cancellationToken
        );

        // A DPoP-bound token advertises token_type=DPoP; a purely certificate-bound (or unbound) token stays Bearer.
        var tokenType = jwkThumbprint is not null
            ? OpenIdProtocol.TokenTypes.DPoP
            : OpenIdProtocol.TokenTypes.Bearer;

        return new ProofOfPossessionBinding { TokenType = tokenType, Confirmation = confirmation };
    }

    /// <inheritdoc />
    public async ValueTask<IOpenIdError?> ValidateResourceAccessAsync(
        OpenIdContext openIdContext,
        string accessToken,
        TokenConfirmation confirmation,
        CancellationToken cancellationToken
    )
    {
        if (!confirmation.HasValue)
            return null;

        var errorFactory = openIdContext.ErrorFactory;
        var httpContext = openIdContext.Http;
        var request = httpContext.Request;

        if (!string.IsNullOrEmpty(confirmation.JwkThumbprint))
        {
            // A DPoP-bound token MUST be presented with the DPoP authentication scheme (RFC 9449 §7.1).
            var authorization = request.Headers.Authorization.ToString();
            if (
                !authorization.StartsWith(
                    $"{OpenIdProtocol.TokenTypes.DPoP} ",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return InvalidToken(
                    errorFactory,
                    "A DPoP-bound access token must be presented with the 'DPoP' authentication scheme."
                );
            }

            var proofs = request.Headers[OpenIdProtocol.DPoP.HeaderName];
            var proofJwt = proofs.Count == 1 ? proofs[0] : null;
            if (string.IsNullOrEmpty(proofJwt))
            {
                return errorFactory
                    .Create(OpenIdProtocol.ErrorCodes.InvalidDPoPProof)
                    .WithDescription(
                        "A DPoP proof is required to present a DPoP-bound access token."
                    )
                    .WithStatusCode(StatusCodes.Status401Unauthorized);
            }

            // The htu is compared with the URL the tenant publishes for this endpoint, never one built from the request's
            // Host (ADR-1365).
            var httpUri = TenantRequestUri.GetPublishedUri(openIdContext);
            string proofJwkThumbprint;
            try
            {
                var proofRequest = new DPoPProofValidationRequest
                {
                    ProofJwt = proofJwt,
                    HttpMethod = request.Method,
                    HttpUri = httpUri,
                    Settings = openIdContext.Tenant.SettingsProvider.Collection,
                    AccessToken = accessToken,
                };
                proofJwkThumbprint = await DPoPProofValidator.ValidateAsync(
                    openIdContext,
                    proofRequest,
                    cancellationToken
                );
            }
            catch (OpenIdException exception)
            {
                return exception.Error;
            }

            if (
                !string.Equals(
                    proofJwkThumbprint,
                    confirmation.JwkThumbprint,
                    StringComparison.Ordinal
                )
            )
            {
                return errorFactory
                    .Create(OpenIdProtocol.ErrorCodes.InvalidDPoPProof)
                    .WithDescription(
                        "The DPoP proof key does not match the access token's confirmation."
                    )
                    .WithStatusCode(StatusCodes.Status401Unauthorized);
            }
        }

        if (!string.IsNullOrEmpty(confirmation.X509CertificateSha256Thumbprint))
        {
            var certificate = await ClientCertificateResolver.ResolveCertificateAsync(
                openIdContext,
                cancellationToken
            );
            if (certificate is null)
            {
                return InvalidToken(
                    errorFactory,
                    "A client certificate is required to present a certificate-bound access token."
                );
            }

            var certificateHash = SHA256.HashData(certificate.Certificate.RawData);
            var thumbprint = BinaryTextEncoding.EncodeToString(
                certificateHash,
                BinaryTextFormat.Base64UrlStrict
            );
            if (
                !string.Equals(
                    thumbprint,
                    confirmation.X509CertificateSha256Thumbprint,
                    StringComparison.Ordinal
                )
            )
            {
                return InvalidToken(
                    errorFactory,
                    "The client certificate does not match the access token's confirmation."
                );
            }
        }

        return null;
    }

    private static IOpenIdError InvalidToken(
        IOpenIdErrorFactory errorFactory,
        string description
    ) =>
        errorFactory
            .InvalidToken()
            .WithDescription(description)
            .WithStatusCode(StatusCodes.Status401Unauthorized);

    private async ValueTask<string?> EvaluateDPoPAsync(
        OpenIdContext openIdContext,
        OpenIdClient openIdClient,
        HttpContext httpContext,
        CancellationToken cancellationToken
    )
    {
        var errorFactory = openIdContext.ErrorFactory;
        var request = httpContext.Request;
        var proofs = request.Headers[OpenIdProtocol.DPoP.HeaderName];

        // A request carries at most one DPoP proof (RFC 9449 §4.1).
        if (proofs.Count > 1)
        {
            throw errorFactory
                .Create(OpenIdProtocol.ErrorCodes.InvalidDPoPProof)
                .WithDescription("The request contains more than one DPoP proof.")
                .WithStatusCode(StatusCodes.Status400BadRequest)
                .AsException();
        }

        var proofJwt = proofs.Count == 1 ? proofs[0] : null;
        var requireDPoP = openIdClient.Settings.GetValue(
            OpenIdSettingKeys.RequireDPoPBoundAccessTokens
        );

        if (string.IsNullOrEmpty(proofJwt))
        {
            if (requireDPoP)
            {
                throw errorFactory
                    .Create(OpenIdProtocol.ErrorCodes.InvalidDPoPProof)
                    .WithDescription("A DPoP proof is required but was not presented.")
                    .WithStatusCode(StatusCodes.Status400BadRequest)
                    .AsException();
            }

            return null;
        }

        // The htu is compared with the URL the tenant publishes for this endpoint, never one built from the request's
        // Host (ADR-1365).
        var httpUri = TenantRequestUri.GetPublishedUri(openIdContext);

        var proofRequest = new DPoPProofValidationRequest
        {
            ProofJwt = proofJwt,
            HttpMethod = request.Method,
            HttpUri = httpUri,
            Settings = openIdClient.Settings,
        };

        return await DPoPProofValidator.ValidateAsync(
            openIdContext,
            proofRequest,
            cancellationToken
        );
    }

    private async ValueTask<string?> EvaluateMutualTlsAsync(
        OpenIdContext openIdContext,
        bool certificateBindingRequired,
        CancellationToken cancellationToken
    )
    {
        if (!certificateBindingRequired)
            return null;

        var certificate = await ClientCertificateResolver.ResolveCertificateAsync(
            openIdContext,
            cancellationToken
        );

        if (certificate is null)
        {
            throw openIdContext
                .ErrorFactory.InvalidRequest(
                    "A client certificate is required for certificate-bound access tokens."
                )
                .WithStatusCode(StatusCodes.Status400BadRequest)
                .AsException();
        }

        var certificateHash = SHA256.HashData(certificate.Certificate.RawData);
        return BinaryTextEncoding.EncodeToString(certificateHash, BinaryTextFormat.Base64UrlStrict);
    }
}
