// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using NCode.Buffers;
using NCode.Identity.Secrets.KeyWrapping;

namespace NCode.Identity.Secrets.Persistence.Protection;

/// <summary>
/// Wraps and unwraps a key with a root key that is held in memory, using AES-GCM. The key wrappers that keep
/// their root key in the process share this implementation.
/// </summary>
/// <remarks>
/// <para>
/// A wrapped key is the base64url encoding of a random 12-byte nonce, the encrypted key, which is as long as the
/// key, and the 16-byte authentication tag. The context is the associated data, so a wrapped key can only be
/// unwrapped with the context that it was wrapped with.
/// </para>
/// <para>
/// The identifier of a root key is a fingerprint, which is the base64url encoding of the SHA-256 hash of the root
/// key. The fingerprint of a random 256-bit key reveals nothing about the key.
/// </para>
/// </remarks>
// See ADR-1235.
internal static class AesGcmKeyWrap
{
    /// <summary>
    /// The number of characters in a fingerprint, which is the base64url encoding of a SHA-256 hash.
    /// </summary>
    public const int FingerprintLength = 43;

    private const int MinimumWrappedSizeBytes =
        SecretProtectionFormat.NonceSizeBytes + SecretProtectionFormat.TagSizeBytes;

    /// <summary>
    /// Gets the number of characters that <see cref="Wrap{TWriter}"/> writes for a key of a given length.
    /// </summary>
    /// <param name="keyLength">The length of the key to wrap, in bytes.</param>
    /// <returns>The length of the wrapped key as base64url text.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="keyLength"/> is negative.
    /// </exception>
    public static int GetWrappedLength(int keyLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keyLength);

        return BinaryTextEncoding.GetEncodedLength(
            MinimumWrappedSizeBytes + keyLength,
            BinaryTextFormat.Base64UrlStrict
        );
    }

    /// <summary>
    /// Wraps a key with a root key and writes the base64url text of the wrapped key to a writer.
    /// </summary>
    /// <typeparam name="TWriter">The type of the writer that receives the wrapped key.</typeparam>
    /// <param name="rootKey">The root key, which must be a valid AES key.</param>
    /// <param name="key">The key to wrap.</param>
    /// <param name="context">The associated data that is bound to the wrapped key.</param>
    /// <param name="destination">
    /// The writer that receives exactly <see cref="GetWrappedLength"/> characters for the length of
    /// <paramref name="key"/>.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="destination"/> does not provide the requested space.
    /// </exception>
    public static void Wrap<TWriter>(
        ReadOnlySpan<byte> rootKey,
        ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> context,
        ref TWriter destination
    )
        where TWriter : IBufferWriter<char>, allows ref struct
    {
        var wrappedSize = MinimumWrappedSizeBytes + key.Length;
        using var lease = BufferFactory.Rent(
            wrappedSize,
            isSensitive: false,
            out Span<byte> wrapped
        );

        var nonce = wrapped[..SecretProtectionFormat.NonceSizeBytes];
        var ciphertext = wrapped.Slice(SecretProtectionFormat.NonceSizeBytes, key.Length);
        var tag = wrapped[^SecretProtectionFormat.TagSizeBytes..];

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(rootKey, SecretProtectionFormat.TagSizeBytes);
        aes.Encrypt(nonce, key, ciphertext, tag, context);

        var wrappedLength = GetWrappedLength(key.Length);
        var chars = destination.GetSpan(wrappedLength);
        if (
            !BinaryTextEncoding.TryEncode(
                wrapped,
                BinaryTextFormat.Base64UrlStrict,
                chars,
                out var charsWritten
            )
        )
        {
            throw new InvalidOperationException(
                "The destination did not provide the requested space."
            );
        }

        destination.Advance(charsWritten);
    }

    /// <summary>
    /// Unwraps a key that was wrapped by <see cref="Wrap{TWriter}"/> and writes it into a buffer that the caller
    /// provides. The caller owns the writer and is responsible for zeroing it when the key is no longer needed.
    /// </summary>
    /// <typeparam name="TWriter">The type of the writer that receives the unwrapped key.</typeparam>
    /// <param name="rootKey">The root key that wrapped the key.</param>
    /// <param name="ciphertext">The wrapped key as base64url text.</param>
    /// <param name="context">The associated data that was bound to the wrapped key.</param>
    /// <param name="destination">
    /// The writer that receives the unwrapped key. It is advanced only on success, and the span that was obtained from
    /// it is zeroed when the key cannot be unwrapped.
    /// </param>
    /// <exception cref="CryptographicException">
    /// Thrown when the wrapped key is empty, is not valid base64url text, is too short, or was altered, or when the
    /// root key or the context does not match the ones that wrapped the key.
    /// </exception>
    public static void Unwrap<TWriter>(
        ReadOnlySpan<byte> rootKey,
        ReadOnlySpan<char> ciphertext,
        ReadOnlySpan<byte> context,
        ref TWriter destination
    )
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var wrappedSize = WrappedKeyCiphertext.GetByteCount(ciphertext);
        if (wrappedSize < MinimumWrappedSizeBytes)
        {
            throw new CryptographicException("The wrapped key is too short.");
        }

        var keyLength = wrappedSize - MinimumWrappedSizeBytes;
        using var lease = BufferFactory.Rent(
            wrappedSize,
            isSensitive: false,
            out Span<byte> wrapped
        );

        WrappedKeyCiphertext.Decode(ciphertext, wrapped);

        var nonce = wrapped[..SecretProtectionFormat.NonceSizeBytes];
        var encrypted = wrapped.Slice(SecretProtectionFormat.NonceSizeBytes, keyLength);
        var tag = wrapped[(SecretProtectionFormat.NonceSizeBytes + keyLength)..];

        var key = destination.GetSpan(keyLength)[..keyLength];
        var succeeded = false;
        try
        {
            using var aes = new AesGcm(rootKey, SecretProtectionFormat.TagSizeBytes);
            aes.Decrypt(nonce, encrypted, tag, key, context);

            succeeded = true;
        }
        finally
        {
            if (!succeeded)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }

        destination.Advance(keyLength);
    }

    /// <summary>
    /// Computes the fingerprint of a root key, which is the identifier that a wrapped key records for the root key
    /// that wrapped it.
    /// </summary>
    /// <param name="rootKey">The root key.</param>
    /// <param name="destination">
    /// The buffer that receives the base64url encoding of the SHA-256 hash of the root key, which must be at least
    /// <see cref="FingerprintLength"/> characters long.
    /// </param>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="destination"/> is shorter than <see cref="FingerprintLength"/>.
    /// </exception>
    public static void ComputeFingerprint(ReadOnlySpan<byte> rootKey, Span<char> destination)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(rootKey, hash);

        if (
            !BinaryTextEncoding.TryEncode(
                hash,
                BinaryTextFormat.Base64UrlStrict,
                destination,
                out _
            )
        )
        {
            throw new ArgumentException(
                "The destination is too small to hold the fingerprint.",
                nameof(destination)
            );
        }
    }
}
