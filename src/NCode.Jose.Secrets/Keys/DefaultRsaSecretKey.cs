// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using NCode.Identity.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Keys;

/// <summary>
/// Provides a default implementation of the <see cref="RsaSecretKey"/> abstraction that holds the <c>PKCS#8</c> private
/// key protected in memory.
/// </summary>
internal class DefaultRsaSecretKey(
    ISecretKeyMaterialProtector protector,
    KeyMetadata metadata,
    int modulusSizeBits,
    ReadOnlyMemory<byte> protectedPkcs8PrivateKey,
    ReadOnlyMemory<byte>? certificateRawData,
    IReadOnlyList<ReadOnlyMemory<byte>>? issuerCertificatesRawData = null
) : RsaSecretKey(metadata, modulusSizeBits, certificateRawData, issuerCertificatesRawData)
{
    private ISecretKeyMaterialProtector Protector { get; } = protector;
    private ReadOnlyMemory<byte> ProtectedPkcs8PrivateKey { get; } = protectedPkcs8PrivateKey;

    /// <inheritdoc />
    public override RSA ExportRSA() =>
        Protector.UnprotectPkcs8PrivateKey(ProtectedPkcs8PrivateKey.Span, RSA.Create);
}
