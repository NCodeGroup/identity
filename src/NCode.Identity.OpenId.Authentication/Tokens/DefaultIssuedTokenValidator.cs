// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Authentication.Settings;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Persistence.Tenants;
using NCode.Identity.OpenId.Settings;
using NCode.Jose;
using NCode.Jose.Json;
using NCode.Jose.Secrets.Keys;
using NCode.Jwt.Validation;

namespace NCode.Identity.OpenId.Authentication.Tokens;

/// <summary>
/// Provides the default implementation of <see cref="IIssuedTokenValidator"/>.
/// </summary>
/// <remarks>
/// The algorithm lists are read from the tenant's effective settings. Every token the tenant issues is protected within
/// the lists of the client and resource servers it was issued for, which narrow the tenant's lists by intersection, so
/// the tenant's lists admit every token it issued and no algorithm it does not permit.
/// </remarks>
// See ADR-1167 (closing the follow-ups of NCodeGroup/Jose ADR-1154 (https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md) and ADR-1158, and the introspection clause of ADR-1112).
internal class DefaultIssuedTokenValidator(
    IJwtValidator jwtValidator,
    ISessionService sessionService,
    IAmbientTenantAccessor ambientTenantAccessor
) : IIssuedTokenValidator
{
    private IJwtValidator JwtValidator { get; } = jwtValidator;
    private ISessionService SessionService { get; } = sessionService;
    private IAmbientTenantAccessor AmbientTenantAccessor { get; } = ambientTenantAccessor;

    /// <inheritdoc />
    public async ValueTask<JwtValidationResult> ValidateAccessTokenAsync(
        OpenIdContext openIdContext,
        string accessToken,
        AccessTokenValidationOptions options,
        CancellationToken cancellationToken
    )
    {
        var openIdTenant = openIdContext.Tenant;
        var settings = openIdTenant.SettingsProvider.Collection;
        var tenantKeys = openIdTenant.SecretsProvider.Collection;

        IReadOnlyCollection<SecretKey> decryptionKeys =
            options.AdditionalDecryptionKeys.Count == 0
                ? tenantKeys
                : [.. tenantKeys, .. options.AdditionalDecryptionKeys];

        // The realm and ownership handlers read roles with ClaimsPrincipal.IsInRole, which keys off the identity's
        // role-claim type; align it with the token's 'role' claim so a 'GlobalAdmin' role is recognized.
        var parameters = new JwtValidationParameters
        {
            RoleClaimType = JoseClaimNames.Payload.Role,
            ValidSignatureAlgorithms = settings.GetPermittedAlgorithms(
                OpenIdSettingKeys.AccessTokenSigningAlgValuesSupported
            ),
            ValidKeyManagementAlgorithms = settings.GetPermittedAlgorithms(
                OpenIdSettingKeys.AccessTokenEncryptionAlgValuesSupported
            ),
            ValidContentEncryptionAlgorithms = settings.GetPermittedAlgorithms(
                OpenIdSettingKeys.AccessTokenEncryptionEncValuesSupported
            ),
            ValidCompressionAlgorithms = [],
        }
            .UseValidationKeys(tenantKeys)
            .UseDecryptionKeys(decryptionKeys)
            .ValidateTokenType(JoseTokenTypes.AccessTokenJwt)
            .ValidateIssuer(openIdTenant.Issuer)
            .ValidateTokenLifeTime();

        if (options.RequiredAudiences.Count > 0)
        {
            parameters.ValidateAudience(options.RequiredAudiences);
        }

        var result = await ValidateAsync(accessToken, parameters, cancellationToken);
        if (!result.IsValid)
        {
            return result;
        }

        var isSessionRevoked = await IsSessionRevokedAsync(
            openIdContext,
            result.DecodedJwt.Payload,
            cancellationToken
        );

        if (!isSessionRevoked)
        {
            return result;
        }

        var revokedException = new JwtValidationException(
            "The end-user session the access token was issued under has been revoked."
        );
        return JwtValidationResult.Fail(
            parameters,
            result.PropertyBag,
            accessToken,
            revokedException
        );
    }

    /// <inheritdoc />
    public async ValueTask<JwtValidationResult> ValidateIdTokenAsync(
        OpenIdContext openIdContext,
        string idToken,
        CancellationToken cancellationToken
    )
    {
        var parameters = CreateIdTokenParameters(openIdContext).ValidateTokenLifeTime();
        return await ValidateAsync(idToken, parameters, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask<JwtValidationResult> ValidateIdTokenHintAsync(
        OpenIdContext openIdContext,
        string idTokenHint,
        CancellationToken cancellationToken
    )
    {
        var openIdTenant = openIdContext.Tenant;
        var settings = openIdTenant.SettingsProvider.Collection;

        // A relying party that received an encrypted ID token may re-encrypt it to the server (RP-Initiated Logout 1.0
        // §2), so a hint is decrypted with the tenant's keys under the tenant's advertised ID-token encryption lists.
        var parameters = CreateIdTokenParameters(openIdContext)
            .UseDecryptionKeys(openIdTenant.SecretsProvider.Collection);
        parameters.ValidKeyManagementAlgorithms = settings.GetPermittedAlgorithms(
            OpenIdSettingKeys.IdTokenEncryptionAlgValuesSupported
        );
        parameters.ValidContentEncryptionAlgorithms = settings.GetPermittedAlgorithms(
            OpenIdSettingKeys.IdTokenEncryptionEncValuesSupported
        );
        parameters.ValidCompressionAlgorithms = [];

        return await ValidateAsync(idTokenHint, parameters, cancellationToken);
    }

    // An ID token is encrypted only to the public key of its client, so the server names no decryption keys and an
    // encrypted ID token is rejected; only a hint, which its client may re-encrypt to the server, is decrypted.
    private static JwtValidationParameters CreateIdTokenParameters(OpenIdContext openIdContext)
    {
        var openIdTenant = openIdContext.Tenant;
        var settings = openIdTenant.SettingsProvider.Collection;

        return new JwtValidationParameters
        {
            RoleClaimType = JoseClaimNames.Payload.Role,
            ValidSignatureAlgorithms = settings.GetPermittedAlgorithms(
                OpenIdSettingKeys.IdTokenSigningAlgValuesSupported
            ),
        }
            .UseValidationKeys(openIdTenant.SecretsProvider.Collection)
            .ValidateTokenType(JoseTokenTypes.Jwt)
            .ValidateIssuer(openIdTenant.Issuer);
    }

    private async ValueTask<JwtValidationResult> ValidateAsync(
        string token,
        JwtValidationParameters parameters,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await JwtValidator.ValidateAsync(token, parameters, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return JwtValidationResult.Fail(parameters, parameters.PropertyBag, token, exception);
        }
    }

    // Only an explicitly revoked session invalidates the token: an absent (aged-out) session grant is not a revocation,
    // and the access token's own short lifetime bounds it.
    private async ValueTask<bool> IsSessionRevokedAsync(
        OpenIdContext openIdContext,
        JsonElement payload,
        CancellationToken cancellationToken
    )
    {
        if (
            !payload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Sid, out var sessionId)
            || string.IsNullOrEmpty(sessionId)
        )
        {
            return false;
        }

        // The management API authenticates its caller before it opens a tenant scope, so the session grant is read in
        // the scope of the tenant that issued the token. See ADR-1018.
        using var tenantScope = AmbientTenantAccessor.BeginScope(openIdContext.Tenant.TenantId);
        var session = await SessionService.GetOrDefaultAsync(
            openIdContext,
            sessionId,
            cancellationToken
        );

        return session is { Status: PersistedGrantStatus.Revoked };
    }
}
