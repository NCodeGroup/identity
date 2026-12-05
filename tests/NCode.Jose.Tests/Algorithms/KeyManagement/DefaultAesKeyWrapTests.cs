// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Buffers;
using NCode.Jose.Algorithms.KeyManagement;
using NCode.Jose.Exceptions;
using ControlAesKeyWrap = Jose.AesKeyWrap;

namespace NCode.Jose.Tests.Algorithms.KeyManagement;

public class DefaultAesKeyWrapTests
{
    private DefaultAesKeyWrap AesKeyWrap { get; } = new();

    [Fact]
    public void LegalCekByteSizes_ReturnsExpected()
    {
        var result = Assert.Single(AesKeyWrap.LegalCekByteSizes);
        Assert.Equal(16, result.MinSize);
        Assert.Equal(int.MaxValue, result.MaxSize);
        Assert.Equal(8, result.SkipSize);
    }

    [Theory]
    [InlineData(16, 24, 2)]
    [InlineData(16 + 8, 24 + 8, 3)]
    [InlineData(16 + 16, 24 + 16, 4)]
    [InlineData(16 + 24, 24 + 24, 5)]
    public void GetCipherTextSizeBytes_WhenGivenValidSizes_ReturnsExpected(
        int contentKeySizeBytes,
        int expectedResult,
        int expectedBlocks
    )
    {
        var result = DefaultAesKeyWrap.GetCipherTextSizeBytes(contentKeySizeBytes, out var blocks);
        Assert.Equal(expectedResult, result);
        Assert.Equal(expectedBlocks, blocks);
    }

    [Fact]
    public void GetCipherTextSizeBytes_WhenCekTooSmall_Throws()
    {
        const int contentKeySizeBytes = 16 - 1;

        var exception = Assert.Throws<JoseException>(() =>
            DefaultAesKeyWrap.GetCipherTextSizeBytes(contentKeySizeBytes, out _)
        );

        Assert.Equal("The CEK must be at least 128 bits.", exception.Message);
    }

    [Fact]
    public void GetCipherTextSizeBytes_WhenCekInvalid_Throws()
    {
        const int contentKeySizeBytes = 16 + 1;

        var exception = Assert.Throws<JoseException>(() =>
            DefaultAesKeyWrap.GetCipherTextSizeBytes(contentKeySizeBytes, out _)
        );

        Assert.Equal("The CEK must be a multiple of 64 bits.", exception.Message);
    }

    [Theory]
    [InlineData(16, 8, 1)]
    [InlineData(16 + 8, 8 + 8, 2)]
    [InlineData(16 + 16, 8 + 16, 3)]
    [InlineData(16 + 24, 8 + 24, 4)]
    public void GetUnwrapKeySizeBytes_WhenGivenValidSizes_ReturnsExpected(
        int encryptedContentKeySizeBytes,
        int expectedResult,
        int expectedBlocks
    )
    {
        var result = DefaultAesKeyWrap.GetUnwrapKeySizeBytes(
            encryptedContentKeySizeBytes,
            out var blocks
        );
        Assert.Equal(expectedResult, result);
        Assert.Equal(expectedBlocks, blocks);
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(16, 16 + 8)]
    [InlineData(16, 16 + 16)]
    [InlineData(16, 16 + 24)]
    [InlineData(24, 16)]
    [InlineData(24, 16 + 8)]
    [InlineData(24, 16 + 16)]
    [InlineData(24, 16 + 24)]
    [InlineData(32, 16)]
    [InlineData(32, 16 + 8)]
    [InlineData(32, 16 + 16)]
    [InlineData(32, 16 + 24)]
    public void RoundTrip_EncryptsAndDecrypts(int kekSizeBytes, int cekSizeBytes)
    {
        Span<byte> kek = new byte[kekSizeBytes];
        Span<byte> cek = new byte[cekSizeBytes];
        Span<byte> encryptedCek = new byte[cekSizeBytes + 8];

        var encryptedCekWriter = encryptedCek.GetFixedBufferWriter();
        AesKeyWrap.WrapKey(kek, cek, ref encryptedCekWriter);
        Assert.Equal(cekSizeBytes + 8, encryptedCekWriter.WrittenCount);

        var controlResult = ControlAesKeyWrap.Unwrap(encryptedCek.ToArray(), kek.ToArray());
        Assert.Equal(controlResult, cek.ToArray());

        var decryptedCekWriter = cek.GetFixedBufferWriter();
        AesKeyWrap.UnwrapKey(kek, encryptedCek, ref decryptedCekWriter);
        Assert.Equal(cekSizeBytes, decryptedCekWriter.WrittenCount);
        Assert.Equal(controlResult, cek.ToArray());
    }
}
