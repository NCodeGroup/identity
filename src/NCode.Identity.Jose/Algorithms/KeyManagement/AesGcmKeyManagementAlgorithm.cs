// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using NCode.Buffers;
using NCode.Identity.Jose.Exceptions;
using NCode.Identity.Json;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Jose.Algorithms.KeyManagement;

/// <summary>
/// Provides an implementation of <see cref="KeyManagementAlgorithm"/> that uses the <c>AES GCM</c> cryptographic algorithm for key management.
/// </summary>
/// <param name="code">Contains a <see cref="string"/> value that uniquely identifies the cryptographic algorithm.</param>
/// <param name="kekSizeBits">Contains the legal size, in bits, of the key encryption key (KEK).</param>
internal class AesGcmKeyManagementAlgorithm(string code, int kekSizeBits)
    : CommonKeyManagementAlgorithm
{
    private const int IvSizeBytes = 96 >> 3;
    private const int TagSizeBytes = 128 >> 3;

    private static IEnumerable<KeySizes> StaticCekByteSizes { get; } =
    [new(minSize: 1, maxSize: int.MaxValue, skipSize: 1)];

    /// <inheritdoc />
    public override string Code { get; } = code;

    /// <inheritdoc />
    public override IReadOnlyList<AlgorithmKeyType> KeyTypes { get; } =
    [
        new(
            typeof(SymmetricSecretKey),
            [new KeySizes(minSize: kekSizeBits, maxSize: kekSizeBits, skipSize: 0)]
        ),
    ];

    private IReadOnlyList<KeySizes> KeyBitSizes => KeyTypes[0].KeyBitSizes;

    /// <inheritdoc />
    public override IEnumerable<KeySizes> GetLegalCekByteSizes(int kekSizeBits) =>
        StaticCekByteSizes;

    /// <inheritdoc />
    public override int GetEncryptedContentKeySizeBytes(int kekSizeBits, int cekSizeBytes) =>
        cekSizeBytes;

    /// <inheritdoc />
    public override void WrapKey(
        SecretKey secretKey,
        IDictionary<string, object> header,
        ReadOnlySpan<byte> contentKey,
        IBufferWriter<byte> encryptedContentKeyWriter
    )
    {
        var validatedSecretKey = secretKey.Validate<SymmetricSecretKey>(KeyBitSizes);

        using var privateKeyBuffer = BufferFactory.CreateContiguousBufferWriter(
            isSensitive: true,
            secretKey.KeySizeBytes
        );
        IBufferWriter<byte> privateKeyWriter = privateKeyBuffer;

        validatedSecretKey.ExportPrivateKey(ref privateKeyWriter);
        Debug.Assert(privateKeyBuffer.WrittenCount == validatedSecretKey.KeySizeBytes);

        var privateKeySpan = privateKeyBuffer.WrittenSpan;

        using var key = new AesGcm(privateKeySpan, TagSizeBytes);

        Span<byte> stack = stackalloc byte[IvSizeBytes + TagSizeBytes];
        var iv = stack[..IvSizeBytes];
        var tag = stack[IvSizeBytes..];

        RandomNumberGenerator.Fill(iv);

        // Output size = Input size
        var spanLength = contentKey.Length;
        var encryptedContentKeySpan = encryptedContentKeyWriter.GetSpan(spanLength)[..spanLength];
        key.Encrypt(iv, contentKey, encryptedContentKeySpan, tag);
        encryptedContentKeyWriter.Advance(spanLength);

        header[JoseClaimNames.Header.Iv] = BinaryTextEncoding.EncodeToString(
            iv,
            BinaryTextFormat.Base64UrlStrict
        );
        header[JoseClaimNames.Header.Tag] = BinaryTextEncoding.EncodeToString(
            tag,
            BinaryTextFormat.Base64UrlStrict
        );
    }

    /// <inheritdoc />
    public override bool TryUnwrapKey(
        SecretKey secretKey,
        JsonElement header,
        ReadOnlySpan<byte> encryptedContentKey,
        Span<byte> contentKey,
        out int bytesWritten
    )
    {
        var validatedSecretKey = secretKey.Validate<SymmetricSecretKey>(KeyBitSizes);

        // Output size = Input size
        if (contentKey.Length < encryptedContentKey.Length)
        {
            bytesWritten = 0;
            return false;
        }

        Span<byte> stack = stackalloc byte[IvSizeBytes + TagSizeBytes];
        var iv = stack[..IvSizeBytes];
        var tag = stack[IvSizeBytes..];

        ValidateHeaderForUnwrap(header, iv, tag);

        using var privateKeyBuffer = BufferFactory.CreateContiguousBufferWriter(
            isSensitive: true,
            secretKey.KeySizeBytes
        );
        IBufferWriter<byte> privateKeyWriter = privateKeyBuffer;

        validatedSecretKey.ExportPrivateKey(ref privateKeyWriter);
        Debug.Assert(privateKeyBuffer.WrittenCount == validatedSecretKey.KeySizeBytes);

        var privateKeySpan = privateKeyBuffer.WrittenSpan;

        try
        {
            using var key = new AesGcm(privateKeySpan, TagSizeBytes);
            key.Decrypt(iv, encryptedContentKey, tag, contentKey);
        }
        catch (CryptographicException exception)
        {
            throw new JoseEncryptionException(
                "Failed to decrypt the encrypted content encryption key (CEK).",
                exception
            );
        }

        bytesWritten = encryptedContentKey.Length;
        return true;
    }

    internal static void ValidateHeaderForUnwrap(JsonElement header, Span<byte> iv, Span<byte> tag)
    {
        if (!header.TryGetPropertyValue<string>(JoseClaimNames.Header.Iv, out var ivString))
        {
            throw new JoseException("The JWT header is missing the 'iv' field.");
        }

        // The header's values are base64url without padding (RFC 7515 §2), so a value's length shows its decoded size
        // without decoding it.
        if (
            ivString.Length
            != BinaryTextEncoding.GetEncodedLength(IvSizeBytes, BinaryTextFormat.Base64UrlStrict)
        )
        {
            throw new JoseException("The 'iv' field in the JWT header has an invalid size.");
        }

        bool ivDecoded;
        int ivBytesWritten;
        try
        {
            ivDecoded = BinaryTextEncoding.TryDecode(
                ivString,
                BinaryTextFormat.Base64UrlStrict,
                iv,
                out ivBytesWritten
            );
        }
        catch (Exception exception)
        {
            throw new JoseException(
                "Failed to deserialize the 'iv' field from the JWT header.",
                exception
            );
        }

        if (!ivDecoded || ivBytesWritten != IvSizeBytes)
        {
            throw new JoseException("Failed to deserialize the 'iv' field from the JWT header.");
        }

        if (!header.TryGetPropertyValue<string>(JoseClaimNames.Header.Tag, out var tagString))
        {
            throw new JoseException("The JWT header is missing the 'tag' field.");
        }

        if (
            tagString.Length
            != BinaryTextEncoding.GetEncodedLength(TagSizeBytes, BinaryTextFormat.Base64UrlStrict)
        )
        {
            throw new JoseException("The 'tag' field in the JWT header has an invalid size.");
        }

        bool tagDecoded;
        int tagBytesWritten;
        try
        {
            tagDecoded = BinaryTextEncoding.TryDecode(
                tagString,
                BinaryTextFormat.Base64UrlStrict,
                tag,
                out tagBytesWritten
            );
        }
        catch (Exception exception)
        {
            throw new JoseException(
                "Failed to deserialize the 'tag' field from the JWT header.",
                exception
            );
        }

        if (!tagDecoded || tagBytesWritten != TagSizeBytes)
        {
            throw new JoseException("Failed to deserialize the 'tag' field from the JWT header.");
        }
    }
}
