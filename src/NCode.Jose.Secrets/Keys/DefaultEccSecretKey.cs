// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using NCode.Identity.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Keys;

/// <summary>
/// Provides a default implementation of the <see cref="EccSecretKey"/> abstraction that holds the <c>PKCS#8</c> private
/// key protected in memory.
/// </summary>
/// <remarks>
/// Can be used for either <see cref="ECDsa"/> or <see cref="ECDiffieHellman"/> keys.
/// </remarks>
internal class DefaultEccSecretKey(
    ISecretKeyMaterialProtector protector,
    KeyMetadata metadata,
    string? curveName,
    int curveSizeBits,
    ReadOnlyMemory<byte> protectedPkcs8PrivateKey,
    ReadOnlyMemory<byte>? certificateRawData,
    IReadOnlyList<ReadOnlyMemory<byte>>? issuerCertificatesRawData = null
) : EccSecretKey(metadata, curveName, curveSizeBits, certificateRawData, issuerCertificatesRawData)
{
    private ISecretKeyMaterialProtector Protector { get; } = protector;
    private ReadOnlyMemory<byte> ProtectedPkcs8PrivateKey { get; } = protectedPkcs8PrivateKey;

    /// <inheritdoc />
    public override ECDsa ExportECDsa() =>
        Protector.UnprotectPkcs8PrivateKey(ProtectedPkcs8PrivateKey.Span, ECDsa.Create);

    /// <inheritdoc />
    public override ECDiffieHellman ExportECDiffieHellman() =>
        Protector.UnprotectPkcs8PrivateKey(ProtectedPkcs8PrivateKey.Span, ECDiffieHellman.Create);
}
