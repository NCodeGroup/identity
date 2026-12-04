// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Buffers;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Secrets.KeyTypes;

/// <summary>
/// The built-in <see cref="ISecretKeyTypeDescriptor"/> for <see cref="SecretKeyTypes.Symmetric"/> keys. Symmetric keys
/// have no public key, so <see cref="ISecretKeyTypeDescriptor.SupportsPublicKeyExport"/> is <c>false</c>; their
/// generated material is the one-time reveal value.
/// </summary>
// See ADR-1050.
internal sealed class SymmetricSecretKeyTypeDescriptor(ISecretKeyFactory secretKeyFactory)
    : SecretKeyTypeDescriptor
{
    private ISecretKeyFactory SecretKeyFactory { get; } = secretKeyFactory;

    /// <inheritdoc />
    public override string KeyType => SecretKeyTypes.Symmetric;

    /// <inheritdoc />
    public override Type KeyClrType => typeof(SymmetricSecretKey);

    /// <inheritdoc />
    public override JsonWebKeyTypeDescriptor JwkKeyType => JsonWebKeyTypeDescriptors.Oct;

    /// <inheritdoc />
    public override string? ValidateGeneration(SecretKeyGenerationParameters parameters) =>
        RejectCurveIfPresent(parameters) ?? ValidateKeySizeBits(parameters.KeySizeBits);

    private static string? ValidateKeySizeBits(int keySizeBits) =>
        keySizeBits < 128 || keySizeBits % 8 != 0
            ? $"The symmetric key size '{keySizeBits}' bits is invalid; expected a multiple of 8 "
                + "that is at least 128 bits."
            : null;

    /// <inheritdoc />
    public override GeneratedSecretKeyMaterial GenerateKeyMaterial(
        SecretKeyGenerationParameters parameters,
        SecretKeyMaterialProtector protect
    )
    {
        var keySizeBits = parameters.KeySizeBits;
        if (keySizeBits <= 0 || keySizeBits % 8 != 0)
        {
            throw new ArgumentException(
                "The symmetric key size (in bits) must be a positive multiple of 8.",
                nameof(parameters)
            );
        }

        var keySizeBytes = keySizeBits >> 3;
        using var _ = BufferFactory.RentRandom(
            keySizeBytes,
            isSensitive: true,
            out Span<byte> span
        );

        // Reveal-once plaintext for symmetric shared secrets (ADR-1050); asymmetric private keys stay null.
        var secretMaterial = BinaryTextEncoding.EncodeToString(
            span,
            BinaryTextFormat.Base64UrlStrict
        );

        return new GeneratedSecretKeyMaterial
        {
            ProtectedKeyMaterial = protect(span),
            KeySizeBits = keySizeBits,
            SecretEncoding = SecretEncodings.SymmetricRaw,
            SecretMaterial = secretMaterial,
            PublicKey = null,
        };
    }

    /// <inheritdoc />
    public override SecretKey DeserializeKeyMaterial(
        KeyMetadata metadata,
        string secretEncoding,
        ReadOnlySpan<byte> keyMaterial
    )
    {
        if (secretEncoding != SecretEncodings.SymmetricRaw)
        {
            throw new InvalidOperationException(
                $"The '{secretEncoding}' encoding is not supported for a '{KeyType}' secret."
            );
        }

        return SecretKeyFactory.CreateSymmetric(metadata, keyMaterial);
    }
}
