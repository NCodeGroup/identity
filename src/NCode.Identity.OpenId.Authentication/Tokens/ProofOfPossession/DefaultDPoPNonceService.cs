// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Buffers;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.SharedState;

namespace NCode.Identity.OpenId.Authentication.Tokens.ProofOfPossession;

/// <summary>
/// Provides the default implementation of the <see cref="IDPoPNonceService"/> abstraction over the shared
/// <see cref="IExpiringKeySet"/>, so a server-issued DPoP nonce (RFC 9449 §8) is recognized by every replica that shares
/// the set. A nonce is recorded under its tenant, so a nonce issued for one tenant is not accepted by another.
/// </summary>
internal sealed class DefaultDPoPNonceService(IExpiringKeySet keySet, TimeProvider timeProvider)
    : IDPoPNonceService
{
    private const string Purpose = "dpop_nonce";
    private const int NonceByteLength = 16;

    private static TimeSpan NonceLifetime => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Creates a DPoP nonce.
    /// </summary>
    /// <returns>The lowercase hexadecimal text of <see cref="NonceByteLength"/> random bytes, which are not sensitive
    /// because the server hands the nonce to the client.</returns>
    private static string CreateNonce()
    {
        using var owner = BufferFactory.RentRandom(
            NonceByteLength,
            isSensitive: false,
            out Span<byte> bytes
        );
        return BinaryTextEncoding.EncodeToString(bytes, BinaryTextFormat.HexLower);
    }

    private IExpiringKeySet KeySet { get; } = keySet;

    private TimeProvider TimeProvider { get; } = timeProvider;

    /// <inheritdoc />
    public async ValueTask<string> IssueNonceAsync(
        OpenIdContext openIdContext,
        CancellationToken cancellationToken
    )
    {
        var nonce = CreateNonce();
        var key = ExpiringKeys.Create(Purpose, openIdContext.Tenant.TenantId, nonce);

        // A key already present is a live nonce with this value, which validates just the same.
        var expiresWhen = TimeProvider.GetUtcNow() + NonceLifetime;
        await KeySet.TryAddAsync(key, expiresWhen, cancellationToken);

        return nonce;
    }

    /// <inheritdoc />
    public async ValueTask<bool> ValidateNonceAsync(
        OpenIdContext openIdContext,
        string nonce,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrEmpty(nonce))
            return false;

        var key = ExpiringKeys.Create(Purpose, openIdContext.Tenant.TenantId, nonce);
        return await KeySet.ContainsAsync(key, cancellationToken);
    }
}
