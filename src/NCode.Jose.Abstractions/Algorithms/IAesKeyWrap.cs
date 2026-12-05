// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using JetBrains.Annotations;

namespace NCode.Jose.Algorithms;

/// <summary>
/// Defines cryptographic operations for the <c>AES</c> key wrap algorithm.
/// https://datatracker.ietf.org/doc/html/rfc3394
/// </summary>
[PublicAPI]
public interface IAesKeyWrap
{
    /// <summary>
    /// Gets a collection of <see cref="KeySizes"/> that describe the valid sizes, in bytes, of the content encryption
    /// key (CEK).
    /// </summary>
    IEnumerable<KeySizes> LegalCekByteSizes { get; }

    /// <summary>
    /// Gets the size, in bytes, of the resulting ciphertext for
    /// <see cref="WrapKey{TWriter}(ReadOnlySpan{byte}, ReadOnlySpan{byte}, ref TWriter)"/>.
    /// </summary>
    /// <param name="contentKeySizeBytes">The size, in bytes, of the key encryption key (KEK).</param>
    /// <returns>The size, in bytes, of the resulting ciphertext for
    /// <see cref="WrapKey{TWriter}(ReadOnlySpan{byte}, ReadOnlySpan{byte}, ref TWriter)"/>.</returns>
    int GetEncryptedContentKeySizeBytes(int contentKeySizeBytes);

    /// <summary>
    /// Performs the cryptographic operation of encrypting key data using the AES key wrap algorithm.
    /// </summary>
    /// <param name="keyEncryptionKey">Contains the key encryption key (KEK).</param>
    /// <param name="contentKey">Contains the content encryption key (CEK) that is to be encrypted.</param>
    /// <param name="encryptedContentKeyWriter">Destination for result of encrypting the content key.</param>
    void WrapKey<TWriter>(
        ReadOnlySpan<byte> keyEncryptionKey,
        ReadOnlySpan<byte> contentKey,
        ref TWriter encryptedContentKeyWriter
    )
        where TWriter : IBufferWriter<byte>, allows ref struct;

    /// <summary>
    /// Gets the size, in bytes, of the resulting plaintext for
    /// <see cref="UnwrapKey{TWriter}(ReadOnlySpan{byte}, ReadOnlySpan{byte}, ref TWriter)"/>.
    /// </summary>
    /// <param name="encryptedContentKeySizeBytes">The size, in bytes, of the encrypted key encryption key
    /// (KEK).</param>
    /// <returns>The size, in bytes, of the resulting plaintext for
    /// <see cref="UnwrapKey{TWriter}(ReadOnlySpan{byte}, ReadOnlySpan{byte}, ref TWriter)"/>.</returns>
    int GetContentKeySizeBytes(int encryptedContentKeySizeBytes);

    /// <summary>
    /// Performs the cryptographic operation of decrypting key data using the AES key wrap algorithm.
    /// </summary>
    /// <param name="keyEncryptionKey">Contains the key encryption key (KEK).</param>
    /// <param name="encryptedContentKey">Contains the encrypted content encryption key (CEK) that is to be
    /// decrypted.</param>
    /// <param name="contentKeyWriter">Destination for result of decrypting the encrypted content key.</param>
    void UnwrapKey<TWriter>(
        ReadOnlySpan<byte> keyEncryptionKey,
        ReadOnlySpan<byte> encryptedContentKey,
        ref TWriter contentKeyWriter
    )
        where TWriter : IBufferWriter<byte>, allows ref struct;
}
