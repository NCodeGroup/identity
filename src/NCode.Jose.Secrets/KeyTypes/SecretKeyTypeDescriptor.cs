// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using JetBrains.Annotations;
using NCode.Buffers;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Secrets.KeyTypes;

/// <summary>
/// Provides the common base for <see cref="ISecretKeyTypeDescriptor"/> implementations, deriving the
/// asymmetric/public-key flags from the descriptor's <see cref="KeyClrType"/> and sharing the <c>PKCS#8</c> export
/// routine used by the asymmetric generators. This base takes no dependencies, so a custom key type that constructs its
/// own <see cref="SecretKey"/> can derive from it directly; a descriptor that needs the low-level construction
/// primitives derives from <see cref="AsymmetricSecretKeyTypeDescriptor"/> (which injects the
/// <see cref="ISecretKeyFactory"/>) instead.
/// </summary>
[PublicAPI]
public abstract class SecretKeyTypeDescriptor : ISecretKeyTypeDescriptor
{
    /// <inheritdoc />
    public abstract string KeyType { get; }

    /// <inheritdoc />
    public abstract Type KeyClrType { get; }

    /// <inheritdoc />
    public abstract JsonWebKeyTypeDescriptor? JwkKeyType { get; }

    /// <inheritdoc />
    public bool IsAsymmetric => typeof(AsymmetricSecretKey).IsAssignableFrom(KeyClrType);

    /// <inheritdoc />
    public virtual bool SupportsPublicKeyExport => IsAsymmetric;

    /// <inheritdoc />
    public virtual IReadOnlyCollection<string> PublicKeyImportFormats => [];

    /// <inheritdoc />
    public abstract string? ValidateGeneration(SecretKeyGenerationParameters parameters);

    /// <inheritdoc />
    public abstract GeneratedSecretKeyMaterial GenerateKeyMaterial<TWriter>(
        SecretKeyGenerationParameters parameters,
        ref TWriter keyMaterial
    )
        where TWriter : IBufferWriter<byte>, allows ref struct;

    /// <inheritdoc />
    public virtual ImportedSecretKeyMaterial ImportPublicKeyMaterial<TWriter>(
        SecretKeyImportParameters parameters,
        ref TWriter keyMaterial
    )
        where TWriter : IBufferWriter<byte>, allows ref struct =>
        throw new NotSupportedException(
            $"The '{KeyType}' key type does not support importing public key material."
        );

    /// <inheritdoc />
    public abstract SecretKey DeserializeKeyMaterial(
        KeyMetadata metadata,
        string secretEncoding,
        ReadOnlySpan<byte> keyMaterial
    );

    /// <inheritdoc />
    public virtual ExportedPublicKey? ExportPublicKey(SecretKey secretKey) => null;

    /// <summary>
    /// Exports the <c>PKCS#8</c> private key of the specified asymmetric algorithm to <paramref name="keyMaterial"/>,
    /// asking the writer for a larger span until the export succeeds, and exports the public half as
    /// <c>SubjectPublicKeyInfo</c>.
    /// </summary>
    protected static GeneratedSecretKeyMaterial ExportPkcs8<TWriter>(
        AsymmetricAlgorithm algorithm,
        ref TWriter keyMaterial
    )
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var byteCount = Pkcs8ExportBuffer.InitialSize;
        while (true)
        {
            var span = keyMaterial.GetSpan(byteCount);
            if (algorithm.TryExportPkcs8PrivateKey(span, out var bytesWritten))
            {
                keyMaterial.Advance(bytesWritten);
                return new GeneratedSecretKeyMaterial
                {
                    KeySizeBits = algorithm.KeySize,
                    SecretEncoding = SecretEncodings.Pkcs8,
                    SecretMaterial = null,
                    PublicKey = ExportBase64UrlSubjectPublicKeyInfo(algorithm),
                };
            }

            byteCount = checked(byteCount * 2);
        }
    }

    /// <summary>
    /// Exports the <c>SubjectPublicKeyInfo</c> of the specified asymmetric algorithm into a rented buffer, growing the
    /// buffer until the export succeeds, and returns it base64url-encoded.
    /// </summary>
    private static string ExportBase64UrlSubjectPublicKeyInfo(AsymmetricAlgorithm algorithm)
    {
        var byteCount = 1024;
        while (true)
        {
            using var _ = BufferFactory.Rent(byteCount, isSensitive: false, out Span<byte> span);
            if (algorithm.TryExportSubjectPublicKeyInfo(span, out var bytesWritten))
            {
                return BinaryTextEncoding.EncodeToString(
                    span[..bytesWritten],
                    BinaryTextFormat.Base64UrlStrict
                );
            }

            byteCount = checked(byteCount * 2);
        }
    }

    /// <summary>
    /// Returns a rejection reason when a curve is requested for a key type that does not use elliptic curves, or
    /// <c>null</c> when no curve was requested.
    /// </summary>
    protected static string? RejectCurveIfPresent(SecretKeyGenerationParameters parameters) =>
        parameters.Curve is not null
            ? "The 'curve' parameter is only valid for elliptic-curve (ecc) secrets."
            : null;
}
