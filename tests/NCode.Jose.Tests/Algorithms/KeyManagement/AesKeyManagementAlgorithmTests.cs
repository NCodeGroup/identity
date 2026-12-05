// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Jose;
using NCode.Identity.Secrets.Keys;
using NCode.Jose.Algorithms;
using NCode.Jose.Algorithms.KeyManagement;

namespace NCode.Jose.Tests.Algorithms.KeyManagement;

public class AesKeyManagementAlgorithmTests : BaseTests
{
    private Mock<IAesKeyWrap> MockAesKeyWrap { get; }

    public AesKeyManagementAlgorithmTests()
    {
        MockAesKeyWrap = CreateStrictMock<IAesKeyWrap>();
    }

    private AesKeyManagementAlgorithm CreateAlgorithm(
        int? kekSizeBits = null,
        IAesKeyWrap? aesKeyWrap = null
    ) => new(aesKeyWrap ?? MockAesKeyWrap.Object, "code", kekSizeBits ?? 128);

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
        var kekSizeBits = Random.Shared.Next();
        var algorithm = CreateAlgorithm(kekSizeBits);
        var result = Assert.Single(Assert.Single(algorithm.KeyTypes).KeyBitSizes);
        Assert.Equal(kekSizeBits, result.MinSize);
        Assert.Equal(kekSizeBits, result.MaxSize);
        Assert.Equal(0, result.SkipSize);
    }

    [Fact]
    public void GetLegalCekByteSizes_ReturnsExpected()
    {
        var kekSizeBits = Random.Shared.Next();
        var legalCekByteSizes = new KeySizes[] { new(-1, -1, 0) };

        MockAesKeyWrap.Setup(x => x.LegalCekByteSizes).Returns(legalCekByteSizes).Verifiable();

        var algorithm = CreateAlgorithm();
        Assert.Same(legalCekByteSizes, algorithm.GetLegalCekByteSizes(kekSizeBits));
    }

    [Fact]
    public void GetEncryptedContentKeySizeBytes_ReturnsExpected()
    {
        var kekSizeBits = Random.Shared.Next();
        var cekSizeBytes = Random.Shared.Next();
        var expected = Random.Shared.Next();

        MockAesKeyWrap
            .Setup(x => x.GetEncryptedContentKeySizeBytes(cekSizeBytes))
            .Returns(expected)
            .Verifiable();

        var algorithm = CreateAlgorithm();
        var result = algorithm.GetEncryptedContentKeySizeBytes(kekSizeBits, cekSizeBytes);
        Assert.Equal(expected, result);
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

        var aesKeyWrap = new DefaultAesKeyWrap();

        var kekSizeBytes = kekSizeBits >> 3;
        Span<byte> kek = new byte[kekSizeBytes];

        var metadata = new KeyMetadata { KeyId = keyId };
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, kek);

        var cekSizeBytes = cekSizeBits >> 3;
        var encryptedCekSizeBytes = aesKeyWrap.GetEncryptedContentKeySizeBytes(cekSizeBytes);
        Span<byte> cek = new byte[cekSizeBytes];
        Span<byte> decryptedCek = new byte[cekSizeBytes];
        var encryptedCekWriter = new ArrayBufferWriter<byte>(encryptedCekSizeBytes);

        var headerForWrap = new Dictionary<string, object>();
        var algorithm = CreateAlgorithm(kekSizeBits, DefaultAesKeyWrap.Singleton);

        algorithm.WrapKey(secretKey, headerForWrap, cek, encryptedCekWriter);
        Assert.Equal(encryptedCekSizeBytes, encryptedCekWriter.WrittenCount);

        var controlAlgorithm = new AesKeyWrapManagement(kekSizeBits);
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
}
