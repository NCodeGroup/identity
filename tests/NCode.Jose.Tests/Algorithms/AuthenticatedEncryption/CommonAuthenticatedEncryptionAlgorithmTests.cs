// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using NCode.Jose.Algorithms;

namespace NCode.Jose.Tests.Algorithms.AuthenticatedEncryption;

public class CommonAuthenticatedEncryptionAlgorithmTests : BaseTests
{
    private Mock<AuthenticatedEncryptionAlgorithm> MockAlgorithm { get; }
    private DummyCommonAuthenticatedEncryptionAlgorithm Algorithm { get; }

    public CommonAuthenticatedEncryptionAlgorithmTests()
    {
        MockAlgorithm = CreatePartialMock<AuthenticatedEncryptionAlgorithm>();
        Algorithm = new DummyCommonAuthenticatedEncryptionAlgorithm(MockAlgorithm.Object);
    }

    [Fact]
    public void Type_ReturnsAuthenticatedEncryption()
    {
        var actual = Algorithm.Type;
        Assert.Equal(AlgorithmType.AuthenticatedEncryption, actual);
    }

    [Fact]
    public void ContentKeyBitSizes_ReturnsExpected()
    {
        const int contentKeySizeBytes = 7;
        const int contentKeySizeBits = contentKeySizeBytes << 3;

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        var results = Algorithm.ContentKeyBitSizes;
        var result = Assert.Single(results);
        Assert.Equal(contentKeySizeBits, result.MinSize);
        Assert.Equal(contentKeySizeBits, result.MaxSize);
        Assert.Equal(0, result.SkipSize);
    }

    [Fact]
    public void ContentKeySizeBits_ReturnsExpected()
    {
        const int contentKeySizeBytes = 7;
        const int contentKeySizeBits = contentKeySizeBytes << 3;

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        var result = Algorithm.ContentKeySizeBits;
        Assert.Equal(contentKeySizeBits, result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateParameters_WhenGivenValidInput_Succeeds(bool encrypt)
    {
        const int contentKeySizeBytes = 7;
        const int nonceSizeBytes = 8;
        const int plainTextSizeBytes = 9;
        const int cipherTextSizeBytes = 10;
        const int authenticationTagSizeBytes = 11;

        Span<byte> cek = new byte[contentKeySizeBytes];
        Span<byte> nonce = new byte[nonceSizeBytes];
        Span<byte> plainText = new byte[plainTextSizeBytes];
        Span<byte> cipherText = new byte[cipherTextSizeBytes];
        Span<byte> authenticationTag = new byte[authenticationTagSizeBytes];

        RandomNumberGenerator.Fill(cek);
        RandomNumberGenerator.Fill(nonce);
        RandomNumberGenerator.Fill(plainText);
        RandomNumberGenerator.Fill(cipherText);
        RandomNumberGenerator.Fill(authenticationTag);

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        MockAlgorithm.Setup(x => x.NonceSizeBytes).Returns(nonceSizeBytes).Verifiable();

        if (encrypt)
        {
            MockAlgorithm
                .Setup(x => x.GetCipherTextSizeBytes(plainTextSizeBytes))
                .Returns(cipherTextSizeBytes)
                .Verifiable();
        }

        MockAlgorithm
            .Setup(x => x.AuthenticationTagSizeBytes)
            .Returns(authenticationTagSizeBytes)
            .Verifiable();

        Algorithm.ValidateParameters(encrypt, cek, nonce, plainText, cipherText, authenticationTag);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateParameters_WhenGivenInvalidCek_Throws(bool encrypt)
    {
        const int contentKeySizeBytes = 7;
        const int nonceSizeBytes = 8;
        const int plainTextSizeBytes = 9;
        const int cipherTextSizeBytes = 10;
        const int authenticationTagSizeBytes = 11;

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        var exception = Assert.Throws<ArgumentException>(() =>
        {
            Span<byte> cek = new byte[contentKeySizeBytes + 1];
            Span<byte> nonce = new byte[nonceSizeBytes];
            Span<byte> plainText = new byte[plainTextSizeBytes];
            Span<byte> cipherText = new byte[cipherTextSizeBytes];
            Span<byte> authenticationTag = new byte[authenticationTagSizeBytes];

            RandomNumberGenerator.Fill(cek);
            RandomNumberGenerator.Fill(nonce);
            RandomNumberGenerator.Fill(plainText);
            RandomNumberGenerator.Fill(cipherText);
            RandomNumberGenerator.Fill(authenticationTag);

            Algorithm.ValidateParameters(
                encrypt,
                cek,
                nonce,
                plainText,
                cipherText,
                authenticationTag
            );
        });

        Assert.Equal(
            "The specified content encryption key (CEK) does not have a valid size for this cryptographic algorithm. (Parameter 'cek')",
            exception.Message
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateParameters_WhenGivenInvalidNonce_Throws(bool encrypt)
    {
        const int contentKeySizeBytes = 7;
        const int nonceSizeBytes = 8;
        const int plainTextSizeBytes = 9;
        const int cipherTextSizeBytes = 10;
        const int authenticationTagSizeBytes = 11;

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        MockAlgorithm.Setup(x => x.NonceSizeBytes).Returns(nonceSizeBytes).Verifiable();

        var exception = Assert.Throws<ArgumentException>(() =>
        {
            Span<byte> cek = new byte[contentKeySizeBytes];
            Span<byte> nonce = new byte[nonceSizeBytes + 1];
            Span<byte> plainText = new byte[plainTextSizeBytes];
            Span<byte> cipherText = new byte[cipherTextSizeBytes];
            Span<byte> authenticationTag = new byte[authenticationTagSizeBytes];

            RandomNumberGenerator.Fill(cek);
            RandomNumberGenerator.Fill(nonce);
            RandomNumberGenerator.Fill(plainText);
            RandomNumberGenerator.Fill(cipherText);
            RandomNumberGenerator.Fill(authenticationTag);

            Algorithm.ValidateParameters(
                encrypt,
                cek,
                nonce,
                plainText,
                cipherText,
                authenticationTag
            );
        });

        Assert.Equal(
            "The specified nonce does not have a valid size for this cryptographic algorithm. (Parameter 'nonce')",
            exception.Message
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateParameters_WhenGivenInvalidPlainText_Throws(bool encrypt)
    {
        const int contentKeySizeBytes = 7;
        const int nonceSizeBytes = 8;
        const int plainTextSizeBytes = 9;
        const int cipherTextSizeBytes = 10;
        const int authenticationTagSizeBytes = 11;

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        MockAlgorithm.Setup(x => x.NonceSizeBytes).Returns(nonceSizeBytes).Verifiable();

        if (encrypt)
        {
            MockAlgorithm
                .Setup(x => x.GetCipherTextSizeBytes(plainTextSizeBytes))
                .Returns(cipherTextSizeBytes)
                .Verifiable();
        }
        else
        {
            MockAlgorithm
                .Setup(x => x.AuthenticationTagSizeBytes)
                .Returns(authenticationTagSizeBytes)
                .Verifiable();
        }

        if (encrypt)
        {
            var exception = Assert.Throws<ArgumentException>(() =>
            {
                Span<byte> cek = new byte[contentKeySizeBytes];
                Span<byte> nonce = new byte[nonceSizeBytes];
                Span<byte> plainText = new byte[plainTextSizeBytes + 1];
                Span<byte> cipherText = new byte[cipherTextSizeBytes];
                Span<byte> authenticationTag = new byte[authenticationTagSizeBytes];

                RandomNumberGenerator.Fill(cek);
                RandomNumberGenerator.Fill(nonce);
                RandomNumberGenerator.Fill(plainText);
                RandomNumberGenerator.Fill(cipherText);
                RandomNumberGenerator.Fill(authenticationTag);

                Algorithm.ValidateParameters(
                    encrypt,
                    cek,
                    nonce,
                    plainText,
                    cipherText,
                    authenticationTag
                );
            });

            Assert.Equal(
                "The specified plain text and cipher text do not have a valid size for this cryptographic algorithm. (Parameter 'cipherText')",
                exception.Message
            );
        }
        else
        {
            Span<byte> cek = new byte[contentKeySizeBytes];
            Span<byte> nonce = new byte[nonceSizeBytes];
            Span<byte> plainText = new byte[plainTextSizeBytes + 1];
            Span<byte> cipherText = new byte[cipherTextSizeBytes];
            Span<byte> authenticationTag = new byte[authenticationTagSizeBytes];

            RandomNumberGenerator.Fill(cek);
            RandomNumberGenerator.Fill(nonce);
            RandomNumberGenerator.Fill(plainText);
            RandomNumberGenerator.Fill(cipherText);
            RandomNumberGenerator.Fill(authenticationTag);

            Algorithm.ValidateParameters(
                encrypt,
                cek,
                nonce,
                plainText,
                cipherText,
                authenticationTag
            );
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateParameters_WhenGivenInvalidAuthenticationTag_Throws(bool encrypt)
    {
        const int contentKeySizeBytes = 7;
        const int nonceSizeBytes = 8;
        const int plainTextSizeBytes = 9;
        const int cipherTextSizeBytes = 10;
        const int authenticationTagSizeBytes = 11;

        MockAlgorithm.Setup(x => x.ContentKeySizeBytes).Returns(contentKeySizeBytes).Verifiable();

        MockAlgorithm.Setup(x => x.NonceSizeBytes).Returns(nonceSizeBytes).Verifiable();

        if (encrypt)
        {
            MockAlgorithm
                .Setup(x => x.GetCipherTextSizeBytes(plainTextSizeBytes))
                .Returns(cipherTextSizeBytes)
                .Verifiable();
        }

        MockAlgorithm
            .Setup(x => x.AuthenticationTagSizeBytes)
            .Returns(authenticationTagSizeBytes)
            .Verifiable();

        var exception = Assert.Throws<ArgumentException>(() =>
        {
            Span<byte> cek = new byte[contentKeySizeBytes];
            Span<byte> nonce = new byte[nonceSizeBytes];
            Span<byte> plainText = new byte[plainTextSizeBytes];
            Span<byte> cipherText = new byte[cipherTextSizeBytes];
            Span<byte> authenticationTag = new byte[authenticationTagSizeBytes + 1];

            RandomNumberGenerator.Fill(cek);
            RandomNumberGenerator.Fill(nonce);
            RandomNumberGenerator.Fill(plainText);
            RandomNumberGenerator.Fill(cipherText);
            RandomNumberGenerator.Fill(authenticationTag);

            Algorithm.ValidateParameters(
                encrypt,
                cek,
                nonce,
                plainText,
                cipherText,
                authenticationTag
            );
        });

        Assert.Equal(
            "The specified authentication tag does not have a valid size for this cryptographic algorithm. (Parameter 'authenticationTag')",
            exception.Message
        );
    }
}
