// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using JetBrains.Annotations;
using NCode.Identity.Secrets.Keys;
using NCode.Jose.Exceptions;

namespace NCode.Jose.Algorithms;

/// <summary>
/// Provides methods for all cryptographic key management algorithms.
/// </summary>
[PublicAPI]
public abstract class KeyManagementAlgorithm : KeyedAlgorithm
{
    /// <inheritdoc />
    public override AlgorithmType Type => AlgorithmType.KeyManagement;

    /// <summary>
    /// Gets a value indicating whether this algorithm can wrap an externally-supplied content encryption key (CEK) via
    /// <see cref="WrapKey"/>. This is <c>true</c> for key-wrapping and key-encryption algorithms and <c>false</c> for
    /// direct key-agreement algorithms (<c>dir</c> and <c>ECDH-ES</c>) that derive the CEK themselves. Only algorithms
    /// that support key wrapping can be used with multiple recipients in the JWE JSON serialization.
    /// </summary>
    public virtual bool SupportsKeyWrapping => true;

    /// <summary>
    /// Gets the legal key sizes, in bytes, of the content encryption key (CEK) given the specified size, in bits, of
    /// the key encryption key (KEK).
    /// </summary>
    /// <param name="kekSizeBits">The size, int bits, of the key encryption key (KEK).</param>
    /// <returns>The legal sizes, in bytes, of the content encryption key (CEK).</returns>
    public abstract IEnumerable<KeySizes> GetLegalCekByteSizes(int kekSizeBits);

    /// <summary>
    /// Gets the expected size, in bytes, of the encrypted content encryption key (CEK) given both the size, in bits, of
    /// the key encryption key (KEK) and the size, in bytes, of the content encryption key (CEK).
    /// </summary>
    /// <param name="kekSizeBits">The size, in bits, of the key encryption key (KEK).</param>
    /// <param name="cekSizeBytes">The size, in bytes, of the content encryption key (CEK).</param>
    /// <returns>The size, in bytes, of the encrypted content encryption key (CEK).</returns>
    public abstract int GetEncryptedContentKeySizeBytes(int kekSizeBits, int cekSizeBytes);

    /// <summary>
    /// Generates a new content encryption key (CEK).
    /// </summary>
    /// <remarks>
    /// This method doesn't use <see cref="IBufferWriter{T}"/> because the size of the content key is determined by the
    /// calling code.
    /// </remarks>
    /// <param name="secretKey">The key encryption key (KEK), for the current cryptographic algorithm.</param>
    /// <param name="header">The JOSE header for the current cryptographic operation.</param>
    /// <param name="contentKey">Destination for the new content encryption key (CEK).</param>
    public abstract void NewKey(
        SecretKey secretKey,
        IDictionary<string, object> header,
        Span<byte> contentKey
    );

    /// <summary>
    /// Performs the cryptographic operation of encrypting a content encryption key (CEK) with a key encryption key
    /// (KEK).
    /// </summary>
    /// <param name="secretKey">The key encryption key (KEK), for the current cryptographic algorithm.</param>
    /// <param name="header">The JOSE header for the current cryptographic operation.</param>
    /// <param name="contentKey">The content encryption key (CEK) to encrypt.</param>
    /// <param name="encryptedContentKeyWriter">The destination for the encrypted content encryption key (CEK).</param>
    public abstract void WrapKey(
        SecretKey secretKey,
        IDictionary<string, object> header,
        ReadOnlySpan<byte> contentKey,
        IBufferWriter<byte> encryptedContentKeyWriter
    );

    /// <summary>
    /// Performs the cryptographic operation of encrypting a newly generated content encryption key (CEK) with a key
    /// encryption key (KEK).
    /// </summary>
    /// <param name="secretKey">The key encryption key (KEK), for the current cryptographic algorithm.</param>
    /// <param name="header">The JOSE header for the current cryptographic operation.</param>
    /// <param name="contentKey">The destination for the newly generated content encryption key (CEK).</param>
    /// <param name="encryptedContentKeyWriter">The destination for the encrypted content encryption key (CEK).</param>
    public abstract void WrapNewKey(
        SecretKey secretKey,
        IDictionary<string, object> header,
        Span<byte> contentKey,
        IBufferWriter<byte> encryptedContentKeyWriter
    );

    /// <summary>
    /// Performs the cryptographic operation of decrypting an encrypted content encryption key (CEK) with a key
    /// encryption key (KEK) that is key material the process holds. A key whose private half a key management service
    /// holds unwraps through <see cref="UnwrapKeyAsync"/>.
    /// </summary>
    /// <remarks>
    /// This method doesn't use <see cref="IBufferWriter{T}"/> because the size of the content key is determined by the
    /// calling code.
    /// </remarks>
    /// <param name="secretKey">The key encryption key (KEK), for the current cryptographic algorithm.</param>
    /// <param name="header">The JOSE header for the current cryptographic operation.</param>
    /// <param name="encryptedContentKey">The encrypted content encryption key (CEK) to decrypt.</param>
    /// <param name="contentKey">The destination for the decrypted content encryption key (CEK).</param>
    /// <param name="bytesWritten">When this method returns, contains a value that indicates the number of bytes written
    /// to <paramref name="contentKey"/>.</param>
    /// <returns><c>true</c> if <paramref name="encryptedContentKey"/> is big enough to receive the output; otherwise,
    /// <c>false</c>.</returns>
    public abstract bool TryUnwrapKey(
        SecretKey secretKey,
        JsonElement header,
        ReadOnlySpan<byte> encryptedContentKey,
        Span<byte> contentKey,
        out int bytesWritten
    );

    /// <summary>
    /// Decrypts an encrypted content encryption key (CEK) with a key that the process holds or that a key management
    /// service holds. A local key unwraps synchronously, so the returned task is already completed; an algorithm that
    /// unwraps with a remote key overrides it.
    /// </summary>
    /// <param name="secretKey">The key encryption key (KEK), for the current cryptographic algorithm.</param>
    /// <param name="header">The JOSE header for the current cryptographic operation.</param>
    /// <param name="encryptedContentKey">The encrypted content encryption key (CEK) to decrypt.</param>
    /// <param name="contentKey">The destination for the decrypted content encryption key (CEK).</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The number of bytes written to <paramref name="contentKey"/>.</returns>
    /// <exception cref="JoseInvalidAlgorithmException">The algorithm cannot unwrap a content key with a remote
    /// key.</exception>
    /// <exception cref="JoseException">The content key buffer is too small.</exception>
    // See ADR-1471.
    public virtual ValueTask<int> UnwrapKeyAsync(
        SecretKey secretKey,
        JsonElement header,
        ReadOnlyMemory<byte> encryptedContentKey,
        Memory<byte> contentKey,
        CancellationToken cancellationToken
    )
    {
        if (secretKey is IRemoteSecretKey)
            throw new JoseInvalidAlgorithmException(
                $"The algorithm '{Code}' cannot unwrap a content key with a key that a key management service holds."
            );

        if (
            !TryUnwrapKey(
                secretKey,
                header,
                encryptedContentKey.Span,
                contentKey.Span,
                out var bytesWritten
            )
        )
            throw new JoseException("The content key buffer is too small.");

        return ValueTask.FromResult(bytesWritten);
    }
}
