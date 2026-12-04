// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Keys;

/// <summary>
/// Provides a default implementation for the <see cref="SymmetricSecretKey"/> abstraction that holds its key protected
/// in memory.
/// </summary>
internal class DefaultSymmetricSecretKey(
    ISecretKeyMaterialProtector protector,
    KeyMetadata metadata,
    int keySizeBytes,
    ReadOnlyMemory<byte> protectedPrivateKey
) : SymmetricSecretKey
{
    private ISecretKeyMaterialProtector Protector { get; } = protector;
    private ReadOnlyMemory<byte> ProtectedPrivateKey { get; } = protectedPrivateKey;

    /// <inheritdoc />
    public override KeyMetadata Metadata { get; } = metadata;

    /// <inheritdoc />
    public override int KeySizeBits => KeySizeBytes << 3;

    /// <inheritdoc />
    public override int KeySizeBytes { get; } = keySizeBytes;

    /// <inheritdoc />
    public override void ExportPrivateKey<TWriter>(ref TWriter destination) =>
        Protector.Unprotect(ProtectedPrivateKey.Span, ref destination);
}
