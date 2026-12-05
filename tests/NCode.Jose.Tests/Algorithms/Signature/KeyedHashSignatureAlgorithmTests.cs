// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Jose;
using NCode.Identity.Secrets.Keys;
using NCode.Jose.Algorithms;
using NCode.Jose.Algorithms.Signature;

namespace NCode.Jose.Tests.Algorithms.Signature;

public class KeyedHashSignatureAlgorithmTests : BaseTests
{
    [Fact]
    public void Code_ReturnsCode()
    {
        const string code = nameof(code);
        var anyValidHashAlgorithmName = HashAlgorithmName.SHA384;

        var algorithm = new KeyedHashSignatureAlgorithm(code, anyValidHashAlgorithmName, null!);
        Assert.Equal(code, algorithm.Code);
    }

    [Fact]
    public void KeyType_ReturnsSymmetricSecretKey()
    {
        const string code = nameof(code);
        var anyValidHashAlgorithmName = HashAlgorithmName.SHA384;

        var algorithm = new KeyedHashSignatureAlgorithm(code, anyValidHashAlgorithmName, null!);
        Assert.Equal(typeof(SymmetricSecretKey), Assert.Single(algorithm.KeyTypes).KeyClrType);
    }

    [Theory]
    [InlineData(256)]
    [InlineData(384)]
    [InlineData(512)]
    public void KeyBitSizes_WhenGivenHashSize_ReturnsExpected(int hashSizeBits)
    {
        const string code = nameof(code);

        var hashAlgorithmName = new HashAlgorithmName($"SHA{hashSizeBits}");

        var algorithm = new KeyedHashSignatureAlgorithm(code, hashAlgorithmName, null!);
        var result = Assert.Single(Assert.Single(algorithm.KeyTypes).KeyBitSizes);
        Assert.Equal(hashSizeBits, result.MinSize);
        Assert.Equal(int.MaxValue, result.MaxSize);
        Assert.Equal(8, result.SkipSize);
    }

    [Fact]
    public void IsKeyCompatible_WhenKeyLargeEnough_ReturnsTrue()
    {
        var algorithm = new KeyedHashSignatureAlgorithm(
            AlgorithmCodes.DigitalSignature.HmacSha256,
            HashAlgorithmName.SHA256,
            HMACSHA256.TryHashData
        );
        var metadata = new KeyMetadata { KeyId = "keyId" };
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, new byte[32]);

        Assert.True(algorithm.IsKeyCompatible(secretKey));
    }

    [Fact]
    public void IsKeyCompatible_WhenKeyTooSmall_ReturnsFalse()
    {
        var algorithm = new KeyedHashSignatureAlgorithm(
            AlgorithmCodes.DigitalSignature.HmacSha256,
            HashAlgorithmName.SHA256,
            HMACSHA256.TryHashData
        );
        var metadata = new KeyMetadata { KeyId = "keyId" };
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, new byte[16]);

        Assert.False(algorithm.IsKeyCompatible(secretKey));
    }

    [Fact]
    public void IsKeyCompatible_WhenKeyTypeDiffers_ReturnsFalse()
    {
        var algorithm = new KeyedHashSignatureAlgorithm(
            AlgorithmCodes.DigitalSignature.HmacSha256,
            HashAlgorithmName.SHA256,
            HMACSHA256.TryHashData
        );
        var metadata = new KeyMetadata { KeyId = "keyId" };
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var secretKey = SecretKeyFactory.CreateEcc(metadata, ecdsa);

        Assert.False(algorithm.IsKeyCompatible(secretKey));
    }

    [Theory]
    [InlineData(256)]
    [InlineData(384)]
    [InlineData(512)]
    public void GetSignatureSizeBytes_WhenGivenHashSize_ReturnsExpected(int hashSizeBits)
    {
        const string code = nameof(code);

        var hashSizeBytes = (hashSizeBits + 7) >> 3;
        var hashAlgorithmName = new HashAlgorithmName($"SHA{hashSizeBits}");
        var keySizeBits = Random.Shared.Next(128, 1024);

        var algorithm = new KeyedHashSignatureAlgorithm(code, hashAlgorithmName, null!);
        var result = algorithm.GetSignatureSizeBytes(keySizeBits);
        Assert.Equal(hashSizeBytes, result);
    }

    public static IEnumerable<object[]> GetRoundTripTestData()
    {
        yield return new object[] { 256, 256, (KeyedHashFunctionDelegate)HMACSHA256.TryHashData };
        yield return new object[] { 384, 256, (KeyedHashFunctionDelegate)HMACSHA256.TryHashData };
        yield return new object[] { 512, 256, (KeyedHashFunctionDelegate)HMACSHA256.TryHashData };
        yield return new object[] { 768, 256, (KeyedHashFunctionDelegate)HMACSHA256.TryHashData };

        yield return new object[] { 384, 384, (KeyedHashFunctionDelegate)HMACSHA384.TryHashData };
        yield return new object[] { 512, 384, (KeyedHashFunctionDelegate)HMACSHA384.TryHashData };
        yield return new object[] { 768, 384, (KeyedHashFunctionDelegate)HMACSHA384.TryHashData };

        yield return new object[] { 512, 512, (KeyedHashFunctionDelegate)HMACSHA512.TryHashData };
        yield return new object[] { 768, 512, (KeyedHashFunctionDelegate)HMACSHA512.TryHashData };
    }

    [Theory]
    [MemberData(nameof(GetRoundTripTestData))]
    public void RoundTrip_SignsAndVerifies(
        int keySizeBits,
        int signatureSizeBits,
        KeyedHashFunctionDelegate keyedHashFunction
    )
    {
        const string keyId = nameof(keyId);
        const string code = nameof(code);

        var keySizeBytes = keySizeBits >> 3;
        var hashSizeBytes = signatureSizeBits >> 3;
        var dataSizeBytes = Random.Shared.Next(128, 1024);
        Span<byte> key = new byte[keySizeBytes];
        Span<byte> inputData = stackalloc byte[dataSizeBytes];
        Span<byte> signature = stackalloc byte[hashSizeBytes];
        var hashAlgorithmName = new HashAlgorithmName($"SHA{signatureSizeBits}");

        RandomNumberGenerator.Fill(key);
        RandomNumberGenerator.Fill(inputData);

        var metadata = new KeyMetadata { KeyId = keyId };
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, key);

        var algorithm = new KeyedHashSignatureAlgorithm(code, hashAlgorithmName, keyedHashFunction);

        var signResult = algorithm.TrySign(
            secretKey,
            inputData,
            signature,
            out var signBytesWritten
        );
        Assert.True(signResult);
        Assert.Equal(hashSizeBytes, signBytesWritten);

        var controlAlgorithm = new HmacUsingSha($"SHA{signatureSizeBits}");
        var controlHash = controlAlgorithm.Sign(inputData.ToArray(), key.ToArray());
        Assert.Equal(hashSizeBytes, controlHash.Length);

        var verifyResult = algorithm.Verify(secretKey, inputData, signature);
        Assert.True(verifyResult);

        var verifyHashFromControl = algorithm.Verify(secretKey, inputData, controlHash);
        Assert.True(verifyHashFromControl);

        var verifyHashUsingControl = controlAlgorithm.Verify(
            signature.ToArray(),
            inputData.ToArray(),
            key.ToArray()
        );
        Assert.True(verifyHashUsingControl);
    }
}
