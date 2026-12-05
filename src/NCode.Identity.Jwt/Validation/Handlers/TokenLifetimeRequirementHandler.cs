// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using NCode.Identity.Json;
using NCode.Identity.Time;
using NCode.Jose;

namespace NCode.Identity.Jwt.Validation;

/// <summary>
/// Handles <see cref="TokenLifetimeRequirement"/> by asserting the <c>nbf</c>, <c>iat</c>, and <c>exp</c> payload claims
/// are valid. Each claim, when present, must be an RFC 7519 <c>NumericDate</c>; a present claim that is not fails
/// validation rather than being treated as absent.
/// </summary>
internal sealed class TokenLifetimeRequirementHandler
    : JwtValidationHandler<TokenLifetimeRequirement>
{
    /// <inheritdoc />
    protected override ValueTask HandleRequirementAsync(
        JwtValidationContext context,
        TokenLifetimeRequirement requirement,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (TryGetFailure(context, requirement, out var failureCode, out var failureReason))
            context.Fail(failureCode, failureReason);
        else
            context.Succeed(requirement);

        return ValueTask.CompletedTask;
    }

    private static bool TryGetFailure(
        JwtValidationContext context,
        TokenLifetimeRequirement requirement,
        [NotNullWhen(true)] out string? failureCode,
        [NotNullWhen(true)] out string? failureReason
    )
    {
        var payload = context.DecodedJwt.Payload;
        if (!TryGetOptionalNumericDate(payload, JoseClaimNames.Payload.Nbf, out var notBefore))
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason = "The token's 'nbf' claim is not a valid NumericDate.";
            return true;
        }

        if (!TryGetOptionalNumericDate(payload, JoseClaimNames.Payload.Iat, out var issuedAt))
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason = "The token's 'iat' claim is not a valid NumericDate.";
            return true;
        }

        if (!TryGetOptionalNumericDate(payload, JoseClaimNames.Payload.Exp, out var expires))
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason = "The token's 'exp' claim is not a valid NumericDate.";
            return true;
        }

        if (notBefore is null && requirement.RequireNotBefore)
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason = "The token is missing a not-before time.";
            return true;
        }

        if (issuedAt is null && requirement.RequireIssuedAt)
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason = "The token is missing an issued-at time.";
            return true;
        }

        // A lifetime cap cannot hold for a token that never expires.
        var requireExpirationTime =
            requirement.RequireExpirationTime || requirement.MaxLifetime.HasValue;
        if (expires is null && requireExpirationTime)
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason = "The token is missing an expiration time.";
            return true;
        }

        if (notBefore > expires)
        {
            failureCode = JwtValidationFailureCodes.InvalidLifetime;
            failureReason =
                $"The NotBefore value '{notBefore:O}' cannot be after the Expires value '{expires:O}'.";
            return true;
        }

        var nowTicks = context.TimeProvider.GetTimestampWithPrecisionInSeconds();
        var clockSkewTicks = requirement.ClockSkew.Ticks;
        var latestStartTicks = nowTicks + clockSkewTicks;

        if (notBefore?.UtcTicks > latestStartTicks)
        {
            failureCode = JwtValidationFailureCodes.NotYetValid;
            failureReason = $"The token is not valid before '{notBefore:O}'.";
            return true;
        }

        if (issuedAt?.UtcTicks > latestStartTicks)
        {
            failureCode = JwtValidationFailureCodes.NotYetValid;
            failureReason = $"The token was issued in the future at '{issuedAt:O}'.";
            return true;
        }

        if (expires?.UtcTicks < nowTicks - clockSkewTicks)
        {
            failureCode = JwtValidationFailureCodes.Expired;
            failureReason = $"The token is not valid after '{expires:O}'.";
            return true;
        }

        if (requirement.MaxLifetime is { } maxLifetime && expires is { } expiresAt)
        {
            // Measured from the earliest asserted start; a token asserting none starts at latestStartTicks.
            var startTicks = Math.Min(
                issuedAt?.UtcTicks ?? latestStartTicks,
                notBefore?.UtcTicks ?? latestStartTicks
            );
            if (expiresAt.UtcTicks - startTicks > maxLifetime.Ticks)
            {
                failureCode = JwtValidationFailureCodes.InvalidLifetime;
                failureReason = $"The token's lifetime exceeds the maximum of '{maxLifetime:c}'.";
                return true;
            }
        }

        failureCode = null;
        failureReason = null;
        return false;
    }

    // An absent claim yields null; a present claim must be a valid NumericDate or the read fails.
    private static bool TryGetOptionalNumericDate(
        JsonElement payload,
        string claimName,
        out DateTimeOffset? value
    )
    {
        if (!payload.TryGetProperty(claimName, out var element))
        {
            value = null;
            return true;
        }

        if (element.TryGetNumericDate(out var instant))
        {
            value = instant;
            return true;
        }

        value = null;
        return false;
    }
}
