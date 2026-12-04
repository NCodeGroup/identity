// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using NCode.Identity.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Keys;

// See the note on AkpSecretKey: ML-DSA PKCS#8 DER is [Experimental] (SYSLIB5006) but spec-fixed (RFC 9881). See ADR-1118.
#pragma warning disable SYSLIB5006

/// <summary>
/// An <see cref="AkpSecretKey"/> that holds the ML-DSA private key as <c>PKCS#8</c> DER, protected in memory. Can both
/// sign and verify.
/// </summary>
internal sealed class DefaultAkpSecretKey(
    ISecretKeyMaterialProtector protector,
    KeyMetadata metadata,
    MLDsaAlgorithm algorithm,
    ReadOnlyMemory<byte> protectedPkcs8PrivateKey,
    ReadOnlyMemory<byte> publicKey,
    ReadOnlyMemory<byte>? certificateRawData
) : AkpSecretKey(metadata, algorithm, publicKey, certificateRawData)
{
    private ISecretKeyMaterialProtector Protector { get; } = protector;
    private ReadOnlyMemory<byte> ProtectedPkcs8PrivateKey { get; } = protectedPkcs8PrivateKey;

    /// <inheritdoc />
    public override bool HasPrivateKey => true;

    /// <inheritdoc />
    public override MLDsa ExportMLDsa()
    {
        using var lease = Protector.RentUnprotected(ProtectedPkcs8PrivateKey.Span, out var pkcs8);
        return MLDsa.ImportPkcs8PrivateKey(pkcs8);
    }
}
