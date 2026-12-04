// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jose;
using NCode.Buffers;
using NCode.Identity.Jose.Algorithms.KeyManagement;
using NCode.Identity.Secrets.Keys;
using JoseException = NCode.Identity.Jose.Exceptions.JoseException;

namespace NCode.Identity.Jose.Tests.Algorithms.KeyManagement;

public class AesGcmKeyManagementAlgorithmTests : BaseTests
{
    private static AesGcmKeyManagementAlgorithm CreateAlgorithm(int? kekSizeBits = null) =>
        new("code", kekSizeBits ?? Random.Shared.Next());

    [Fact]
    public void Code_ReturnsCode()
    {
        var algorithm = CreateAlgorithm();
        Assert.Equal("code", algorithm.Code);
    }

    [Fact]
    public void KeyType_ReturnsSymmetricSecretKey()
    {
        var algorithm = CreateAlgorithm();
        Assert.Equal(typeof(SymmetricSecretKey), Assert.Single(algorithm.KeyTypes).KeyClrType);
    }

    [Fact]
    public void KeyBitSizes_ReturnsExpected()
    {
        const int kekSizeBits = 256;

        var algorithm = CreateAlgorithm(kekSizeBits);
        var result = Assert.Single(Assert.Single(algorithm.KeyTypes).KeyBitSizes);
        Assert.Equal(kekSizeBits, result.MinSize);
        Assert.Equal(kekSizeBits, result.MaxSize);
        Assert.Equal(0, result.SkipSize);
    }

    [Fact]
    public void GetLegalCekByteSizes_ReturnsExpected()
    {
        var algorithm = CreateAlgorithm();
        var results = algorithm.GetLegalCekByteSizes(Random.Shared.Next());
        var result = Assert.Single(results);
        Assert.Equal(1, result.MinSize);
        Assert.Equal(int.MaxValue, result.MaxSize);
        Assert.Equal(1, result.SkipSize);
    }

    [Fact]
    public void GetEncryptedContentKeySizeBytes_ReturnsExpected()
    {
        var kekSizeBits = Random.Shared.Next();
        var cekSizeBytes = Random.Shared.Next();
        var algorithm = CreateAlgorithm();
        var result = algorithm.GetEncryptedContentKeySizeBytes(kekSizeBits, cekSizeBytes);
        Assert.Equal(cekSizeBytes, result);
    }

    [Theory]
    [InlineData(128, 128)]
    [InlineData(128, 256)]
    [InlineData(192, 128)]
    [InlineData(192, 256)]
    [InlineData(256, 128)]
    [InlineData(256, 256)]
    public void RoundTrip_EncryptsAndDecrypts(int kekSizeBits, int cekSizeBits)
    {
        const string keyId = nameof(keyId);

        var algorithm = CreateAlgorithm(kekSizeBits);

        var kekSizeBytes = kekSizeBits >> 3;
        Span<byte> kek = new byte[kekSizeBytes];
        RandomNumberGenerator.Fill(kek);

        var metadata = new KeyMetadata { KeyId = keyId };
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, kek);
        var headerForWrap = new Dictionary<string, object>();

        var cekSizeBytes = cekSizeBits >> 3;
        Span<byte> cek = new byte[cekSizeBytes];
        Span<byte> decryptedCek = new byte[cekSizeBytes];
        var encryptedCekWriter = new ArrayBufferWriter<byte>(cekSizeBytes);
        RandomNumberGenerator.Fill(cek);

        algorithm.WrapKey(secretKey, headerForWrap, cek, encryptedCekWriter);
        Assert.Equal(cekSizeBytes, encryptedCekWriter.WrittenCount);

        var encodedNonce = Assert.IsType<string>(Assert.Contains("iv", headerForWrap));
        var nonceSizeBytes = BinaryTextEncoding.GetMaxDecodedLength(
            encodedNonce.Length,
            BinaryTextFormat.Base64UrlStrict
        );
        Assert.Equal(96 >> 3, nonceSizeBytes);

        var encodedTag = Assert.IsType<string>(Assert.Contains("tag", headerForWrap));
        var tagSizeBytes = BinaryTextEncoding.GetMaxDecodedLength(
            encodedTag.Length,
            BinaryTextFormat.Base64UrlStrict
        );
        Assert.Equal(128 >> 3, tagSizeBytes);

        var controlAlgorithm = new AesGcmKeyWrapManagement(kekSizeBits);
        var controlResult = controlAlgorithm.Unwrap(
            encryptedCekWriter.WrittenSpan.ToArray(),
            kek.ToArray(),
            cekSizeBits,
            headerForWrap
        );
        Assert.Equal(controlResult, cek.ToArray());

        var headerForUnwrap = JsonSerializer.SerializeToElement(headerForWrap);
        var unwrapResult = algorithm.TryUnwrapKey(
            secretKey,
            headerForUnwrap,
            encryptedCekWriter.WrittenSpan,
            decryptedCek,
            out var unwrapBytesWritten
        );
        Assert.True(unwrapResult);
        Assert.Equal(cekSizeBytes, unwrapBytesWritten);
        Assert.Equal(controlResult, decryptedCek.ToArray());
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenMissingIv_Throws()
    {
        var iv = new byte[1];
        var tag = new byte[1];
        var header = new JsonObject();

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal("The JWT header is missing the 'iv' field.", exception.Message);
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenInvalidIvSize_Throws()
    {
        var iv = new byte[1];
        var tag = new byte[1];
        var header = new JsonObject
        {
            ["iv"] = BinaryTextEncoding.EncodeToString(iv, BinaryTextFormat.Base64UrlStrict),
        };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal("The 'iv' field in the JWT header has an invalid size.", exception.Message);
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenInvalidIvValue_Throws()
    {
        var iv = new byte[1];
        var tag = new byte[1];
        var header = new JsonObject
        {
            ["iv"] = new string(
                '!',
                BinaryTextEncoding.GetEncodedLength(96 >> 3, BinaryTextFormat.Base64UrlStrict)
            ),
        };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal(
            "Failed to deserialize the 'iv' field from the JWT header.",
            exception.Message
        );
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenMissingTag_Throws()
    {
        var iv = new byte[96 >> 3];
        var tag = new byte[1];
        var header = new JsonObject
        {
            ["iv"] = BinaryTextEncoding.EncodeToString(iv, BinaryTextFormat.Base64UrlStrict),
        };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal("The JWT header is missing the 'tag' field.", exception.Message);
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenInvalidTagSize_Throws()
    {
        var iv = new byte[96 >> 3];
        var tag = new byte[1];
        var header = new JsonObject
        {
            ["iv"] = BinaryTextEncoding.EncodeToString(iv, BinaryTextFormat.Base64UrlStrict),
            ["tag"] = BinaryTextEncoding.EncodeToString(tag, BinaryTextFormat.Base64UrlStrict),
        };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal("The 'tag' field in the JWT header has an invalid size.", exception.Message);
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenInvalidTagValue_Throws()
    {
        var iv = new byte[96 >> 3];
        var tag = new byte[1];
        var header = new JsonObject
        {
            ["iv"] = BinaryTextEncoding.EncodeToString(iv, BinaryTextFormat.Base64UrlStrict),
            ["tag"] = new string(
                '!',
                BinaryTextEncoding.GetEncodedLength(128 >> 3, BinaryTextFormat.Base64UrlStrict)
            ),
        };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal(
            "Failed to deserialize the 'tag' field from the JWT header.",
            exception.Message
        );
    }

    // A length no base64url value has, which a decoder refuses before it decodes.
    [Fact]
    public void ValidateHeaderForUnwrap_WhenIvHasAnImpossibleLength_Throws()
    {
        var iv = new byte[96 >> 3];
        var tag = new byte[128 >> 3];
        var header = new JsonObject { ["iv"] = new string('A', 17) };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal("The 'iv' field in the JWT header has an invalid size.", exception.Message);
    }

    [Fact]
    public void ValidateHeaderForUnwrap_WhenTagHasAnImpossibleLength_Throws()
    {
        var iv = new byte[96 >> 3];
        var tag = new byte[128 >> 3];
        var header = new JsonObject
        {
            ["iv"] = BinaryTextEncoding.EncodeToString(iv, BinaryTextFormat.Base64UrlStrict),
            ["tag"] = new string('A', 21),
        };

        var headerForUnwrap = header.Deserialize<JsonElement>();

        var exception = Assert.Throws<JoseException>(() =>
            AesGcmKeyManagementAlgorithm.ValidateHeaderForUnwrap(headerForUnwrap, iv, tag)
        );

        Assert.Equal("The 'tag' field in the JWT header has an invalid size.", exception.Message);
    }
}
