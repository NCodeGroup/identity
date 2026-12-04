// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using NCode.Buffers;
using NCode.Identity.Jose.Algorithms;
using NCode.Identity.Jose.EdDsa.Algorithms;
using NCode.Identity.Jose.EdDsa.Keys;
using NCode.Identity.Jose.EdDsa.KeyTypes;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using Xunit;

namespace NCode.Identity.Jose.EdDsa.Tests;

/// <summary>
/// End-to-end tests over the OKP secret-key descriptor and the <c>EdDSA</c> signature algorithm: generate → sign →
/// verify, and public-key export/re-import round-trips through JWK and PEM.
/// </summary>
public class OkpIntegrationTests
{
    #region Helpers

    private static OkpSecretKeyTypeDescriptor CreateDescriptor() =>
        new(new PassThroughSecretKeyMaterialProtector());

    private static EdDsaSignatureAlgorithm CreateAlgorithm() =>
        new(AlgorithmCodes.DigitalSignature.EdDsa, curve: null);

    private static EdDsaSignatureAlgorithm CreateFixedAlgorithm(string code, string curveName)
    {
        Assert.True(OkpCurves.TryGetByName(curveName, out EdwardsOkpCurve? curve));
        return new(code, curve);
    }

    private static OkpSecretKey GeneratePrivateKey(
        OkpSecretKeyTypeDescriptor descriptor,
        string curve,
        int keySizeBits
    )
    {
        var parameters = new SecretKeyGenerationParameters
        {
            KeySizeBits = keySizeBits,
            Curve = curve,
        };
        using var keyMaterial = BufferFactory.CreateContiguousBufferWriter(isSensitive: true);
        IBufferWriter<byte> keyMaterialWriter = keyMaterial;
        var generated = descriptor.GenerateKeyMaterial(parameters, ref keyMaterialWriter);

        Assert.Equal(SecretEncodings.Pkcs8, generated.SecretEncoding);

        var metadata = new KeyMetadata { KeyId = "kid-test", Use = "sig" };
        var secretKey = descriptor.DeserializeKeyMaterial(
            metadata,
            SecretEncodings.Pkcs8,
            keyMaterial.WrittenSpan
        );

        var okpSecretKey = Assert.IsType<OkpSecretKey>(secretKey, exactMatch: false);
        Assert.True(okpSecretKey.HasPrivateKey);
        return okpSecretKey;
    }

    #endregion

    #region GenerateSignVerify

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    public void GenerateSignVerify_RoundTrips(string curve, int keySizeBits)
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateAlgorithm();
        var secretKey = GeneratePrivateKey(descriptor, curve, keySizeBits);

        var message = "the quick brown fox"u8.ToArray();
        var signature = new byte[algorithm.GetSignatureSizeBytes(keySizeBits)];

        var signed = algorithm.TrySign(secretKey, message, signature, out var bytesWritten);

        Assert.True(signed);
        Assert.Equal(signature.Length, bytesWritten);
        Assert.True(algorithm.Verify(secretKey, message, signature));
    }

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    public void Verify_WhenMessageTampered_ReturnsFalse(string curve, int keySizeBits)
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateAlgorithm();
        var secretKey = GeneratePrivateKey(descriptor, curve, keySizeBits);

        var message = "authentic payload"u8.ToArray();
        var signature = new byte[algorithm.GetSignatureSizeBytes(keySizeBits)];
        Assert.True(algorithm.TrySign(secretKey, message, signature, out _));

        var tampered = (byte[])message.Clone();
        tampered[0] ^= 0xFF;

        Assert.False(algorithm.Verify(secretKey, tampered, signature));
    }

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    public void Verify_WhenSignatureTampered_ReturnsFalse(string curve, int keySizeBits)
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateAlgorithm();
        var secretKey = GeneratePrivateKey(descriptor, curve, keySizeBits);

        var message = "authentic payload"u8.ToArray();
        var signature = new byte[algorithm.GetSignatureSizeBytes(keySizeBits)];
        Assert.True(algorithm.TrySign(secretKey, message, signature, out _));

        signature[^1] ^= 0xFF;

        Assert.False(algorithm.Verify(secretKey, message, signature));
    }

    [Fact]
    public void IsKeyCompatible_WhenFixedCurveMatches_ReturnsTrue()
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateFixedAlgorithm(
            AlgorithmCodes.DigitalSignature.Ed25519,
            OkpCurves.Ed25519Name
        );
        var secretKey = GeneratePrivateKey(descriptor, OkpCurves.Ed25519Name, 256);

        Assert.True(algorithm.IsKeyCompatible(secretKey));
    }

    [Fact]
    public void IsKeyCompatible_WhenFixedCurveDiffers_ReturnsFalse()
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateFixedAlgorithm(
            AlgorithmCodes.DigitalSignature.Ed25519,
            OkpCurves.Ed25519Name
        );
        var secretKey = GeneratePrivateKey(descriptor, OkpCurves.Ed448Name, 456);

        Assert.False(algorithm.IsKeyCompatible(secretKey));
    }

    [Theory]
    [InlineData(AlgorithmCodes.DigitalSignature.EdDsa, OkpCurves.Ed25519Name, 256, 64)]
    [InlineData(AlgorithmCodes.DigitalSignature.EdDsa, OkpCurves.Ed448Name, 456, 114)]
    [InlineData(AlgorithmCodes.DigitalSignature.Ed25519, OkpCurves.Ed25519Name, 256, 64)]
    [InlineData(AlgorithmCodes.DigitalSignature.Ed448, OkpCurves.Ed448Name, 456, 114)]
    public void GetTokenHashFunction_ReturnsCurveHashSize(
        string code,
        string keyCurveName,
        int keySizeBits,
        int expected
    )
    {
        var descriptor = CreateDescriptor();
        var algorithm =
            code == AlgorithmCodes.DigitalSignature.EdDsa
                ? CreateAlgorithm()
                : CreateFixedAlgorithm(code, keyCurveName);
        var secretKey = GeneratePrivateKey(descriptor, keyCurveName, keySizeBits);

        var hashFunction = algorithm.GetTokenHashFunction(secretKey, out var hashSizeBytes);

        Assert.NotNull(hashFunction);
        Assert.Equal(expected, hashSizeBytes);
    }

    [Theory]
    [InlineData(AlgorithmCodes.DigitalSignature.Ed25519, OkpCurves.Ed25519Name, 256)]
    [InlineData(AlgorithmCodes.DigitalSignature.Ed448, OkpCurves.Ed448Name, 456)]
    public void TokenHashCompute_UsesCurveHash(string code, string keyCurveName, int keySizeBits)
    {
        const string value = "access-token";
        var ascii = SecureEncoding.ASCII.GetBytes(value);

        var descriptor = CreateDescriptor();
        var algorithm = CreateFixedAlgorithm(code, keyCurveName);
        var secretKey = GeneratePrivateKey(descriptor, keyCurveName, keySizeBits);

        var hashFunction = algorithm.GetTokenHashFunction(secretKey, out var size);

        var expected =
            code == AlgorithmCodes.DigitalSignature.Ed25519
                ? BinaryTextEncoding.EncodeToString(
                    SHA512.HashData(ascii).AsSpan(0, 32),
                    BinaryTextFormat.Base64UrlStrict
                )
                : BinaryTextEncoding.EncodeToString(
                    Shake256.HashData(ascii, 114).AsSpan(0, 57),
                    BinaryTextFormat.Base64UrlStrict
                );

        Span<byte> hashBuffer = stackalloc byte[size];
        Assert.Equal(expected, TokenHash.Compute(hashFunction, value, hashBuffer));
        Assert.True(TokenHash.Verify(hashFunction, value, expected, hashBuffer));
    }

    #endregion

    #region PublicKeyExportImport

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    public void ExportImportJwk_VerifiesSignatureWithPublicKey(string curve, int keySizeBits)
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateAlgorithm();
        var privateKey = GeneratePrivateKey(descriptor, curve, keySizeBits);

        var message = "jwk round-trip"u8.ToArray();
        var signature = new byte[algorithm.GetSignatureSizeBytes(keySizeBits)];
        Assert.True(algorithm.TrySign(privateKey, message, signature, out _));

        var exported = descriptor.ExportPublicKey(privateKey);
        Assert.NotNull(exported);

        var publicKey = ImportPublicKey(
            descriptor,
            SecretKeyImportFormats.Jwk,
            System.Text.Json.JsonSerializer.Serialize(exported.Jwk)
        );

        Assert.False(publicKey.HasPrivateKey);
        Assert.True(algorithm.Verify(publicKey, message, signature));
    }

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    public void ExportImportPem_VerifiesSignatureWithPublicKey(string curve, int keySizeBits)
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateAlgorithm();
        var privateKey = GeneratePrivateKey(descriptor, curve, keySizeBits);

        var message = "pem round-trip"u8.ToArray();
        var signature = new byte[algorithm.GetSignatureSizeBytes(keySizeBits)];
        Assert.True(algorithm.TrySign(privateKey, message, signature, out _));

        var exported = descriptor.ExportPublicKey(privateKey);
        Assert.NotNull(exported);

        var publicKey = ImportPublicKey(descriptor, SecretKeyImportFormats.Pem, exported.Pem);

        Assert.False(publicKey.HasPrivateKey);
        Assert.True(algorithm.Verify(publicKey, message, signature));
    }

    [Fact]
    public void ExportPublicKey_WhenMetadataIsSet_WritesKidUseAndAlg()
    {
        const string keyId = "kid-test";
        const string use = "sig";

        var descriptor = CreateDescriptor();
        var parameters = new SecretKeyGenerationParameters
        {
            KeySizeBits = 256,
            Curve = OkpCurves.Ed25519Name,
        };
        using var keyMaterial = BufferFactory.CreateContiguousBufferWriter(isSensitive: true);
        IBufferWriter<byte> keyMaterialWriter = keyMaterial;
        var generated = descriptor.GenerateKeyMaterial(parameters, ref keyMaterialWriter);
        var metadata = new KeyMetadata
        {
            KeyId = keyId,
            Use = use,
            Algorithm = AlgorithmCodes.DigitalSignature.EdDsa,
        };
        var secretKey = descriptor.DeserializeKeyMaterial(
            metadata,
            SecretEncodings.Pkcs8,
            keyMaterial.WrittenSpan
        );

        var exported = descriptor.ExportPublicKey(secretKey);

        Assert.NotNull(exported);
        Assert.Equal(keyId, exported.Jwk.KeyId);
        Assert.Equal(use, exported.Jwk.PublicKeyUse);
        Assert.Equal(AlgorithmCodes.DigitalSignature.EdDsa, exported.Jwk.Algorithm);
    }

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    public void TrySign_WhenPublicOnlyKey_Throws(string curve, int keySizeBits)
    {
        var descriptor = CreateDescriptor();
        var algorithm = CreateAlgorithm();
        var privateKey = GeneratePrivateKey(descriptor, curve, keySizeBits);

        var exported = descriptor.ExportPublicKey(privateKey);
        Assert.NotNull(exported);
        var publicKey = ImportPublicKey(
            descriptor,
            SecretKeyImportFormats.Jwk,
            System.Text.Json.JsonSerializer.Serialize(exported.Jwk)
        );

        var signature = new byte[algorithm.GetSignatureSizeBytes(keySizeBits)];

        Assert.Throws<InvalidOperationException>(() =>
            algorithm.TrySign(publicKey, "x"u8, signature, out _)
        );
    }

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    [InlineData(OkpCurves.X25519Name, 256)]
    [InlineData(OkpCurves.X448Name, 448)]
    public void GenerateKeyMaterial_StoresThePrivateKeysSubjectPublicKeyInfo(
        string curve,
        int keySizeBits
    )
    {
        var descriptor = CreateDescriptor();
        var parameters = new SecretKeyGenerationParameters
        {
            KeySizeBits = keySizeBits,
            Curve = curve,
        };
        using var keyMaterial = BufferFactory.CreateContiguousBufferWriter(isSensitive: true);
        IBufferWriter<byte> keyMaterialWriter = keyMaterial;
        var generated = descriptor.GenerateKeyMaterial(parameters, ref keyMaterialWriter);
        Assert.NotNull(generated.PublicKey);

        var metadata = new KeyMetadata { KeyId = "kid-test", Use = "sig" };
        var privateKey = descriptor.DeserializeKeyMaterial(
            metadata,
            SecretEncodings.Pkcs8,
            keyMaterial.WrittenSpan
        );
        var publicKey = descriptor.DeserializeKeyMaterial(
            metadata,
            SecretEncodings.Spki,
            BinaryTextEncoding.DecodeToArray(generated.PublicKey, BinaryTextFormat.Base64UrlStrict)
        );

        var asymmetricPrivateKey = Assert.IsType<AsymmetricSecretKey>(
            privateKey,
            exactMatch: false
        );
        var asymmetricPublicKey = Assert.IsType<AsymmetricSecretKey>(publicKey, exactMatch: false);
        Assert.Equal(
            asymmetricPrivateKey.ExportSubjectPublicKeyInfoPem(),
            asymmetricPublicKey.ExportSubjectPublicKeyInfoPem()
        );
    }

    #region ValidateGeneration

    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 256)]
    [InlineData(OkpCurves.Ed448Name, 456)]
    [InlineData(OkpCurves.X25519Name, 256)]
    [InlineData(OkpCurves.X448Name, 448)]
    public void ValidateGeneration_WhenTheSizeIsTheCurves_ReturnsNull(string curve, int keySizeBits)
    {
        Assert.Null(
            CreateDescriptor()
                .ValidateGeneration(
                    new SecretKeyGenerationParameters { KeySizeBits = keySizeBits, Curve = curve }
                )
        );
    }

    // A curve fixes the size of its keys, so a named curve is refused for any other requested size.
    [Theory]
    [InlineData(OkpCurves.Ed25519Name, 0, 256)]
    [InlineData(OkpCurves.Ed25519Name, 456, 256)]
    [InlineData(OkpCurves.Ed448Name, 448, 456)]
    [InlineData(OkpCurves.X448Name, 456, 448)]
    [InlineData(OkpCurves.X25519Name, 384, 256)]
    public void ValidateGeneration_WhenTheSizeIsNotTheCurves_ReturnsError(
        string curve,
        int keySizeBits,
        int curveSizeBits
    )
    {
        var parameters = new SecretKeyGenerationParameters
        {
            KeySizeBits = keySizeBits,
            Curve = curve,
        };
        var expected =
            $"The OKP key size '{keySizeBits}' bits is invalid for the curve '{curve}', whose keys are "
            + $"{curveSizeBits} bits.";

        var keyMaterial = BufferFactory.CreateArrayBufferWriter();
        Assert.Equal(expected, CreateDescriptor().ValidateGeneration(parameters));
        var exception = Assert.Throws<ArgumentException>(() =>
            CreateDescriptor().GenerateKeyMaterial(parameters, ref keyMaterial)
        );
        Assert.StartsWith(expected, exception.Message, StringComparison.Ordinal);
    }

    // Ed25519 and X25519 keys are both 256 bits, so a size never selects an OKP curve.
    [Theory]
    [InlineData(256)]
    [InlineData(448)]
    public void ValidateGeneration_WhenNoCurveIsNamed_ReturnsError(int keySizeBits)
    {
        Assert.Equal(
            "An OKP key is generated on a named curve; expected 'Ed25519', 'Ed448', 'X25519', 'X448'.",
            CreateDescriptor()
                .ValidateGeneration(new SecretKeyGenerationParameters { KeySizeBits = keySizeBits })
        );
    }

    [Fact]
    public void ValidateGeneration_WhenTheCurveIsNotSupported_ReturnsError()
    {
        Assert.Equal(
            "The OKP curve 'P-256' is not supported; expected 'Ed25519', 'Ed448', 'X25519', 'X448'.",
            CreateDescriptor()
                .ValidateGeneration(
                    new SecretKeyGenerationParameters { KeySizeBits = 256, Curve = "P-256" }
                )
        );
    }

    #endregion

    [Fact]
    public void JwkKeyType_IsOkp()
    {
        Assert.Same(JsonWebKeyTypeDescriptors.Okp, CreateDescriptor().JwkKeyType);
    }

    [Theory]
    [InlineData("d")]
    [InlineData("k")]
    public void ImportJwk_WhenPrivateMemberPresent_Throws(string privateMember)
    {
        var descriptor = CreateDescriptor();
        var privateKey = GeneratePrivateKey(descriptor, OkpCurves.Ed25519Name, 256);
        var exported = descriptor.ExportPublicKey(privateKey);
        Assert.NotNull(exported);

        var members = System.Text.Json.Nodes.JsonNode.Parse(exported.Jwk.ToJsonString());
        Assert.NotNull(members);
        members[privateMember] = "AAAA";

        var parameters = new SecretKeyImportParameters
        {
            Format = SecretKeyImportFormats.Jwk,
            KeyMaterial = members.ToJsonString(),
        };

        var keyMaterial = BufferFactory.CreateArrayBufferWriter();
        Assert.Throws<ArgumentException>(() =>
            descriptor.ImportPublicKeyMaterial(parameters, ref keyMaterial)
        );
    }

    private static OkpSecretKey ImportPublicKey(
        OkpSecretKeyTypeDescriptor descriptor,
        string format,
        string keyMaterial
    )
    {
        var parameters = new SecretKeyImportParameters
        {
            Format = format,
            KeyMaterial = keyMaterial,
        };
        var spki = BufferFactory.CreateArrayBufferWriter();
        var imported = descriptor.ImportPublicKeyMaterial(parameters, ref spki);

        Assert.Equal(SecretEncodings.Spki, imported.SecretEncoding);

        var metadata = new KeyMetadata { KeyId = "kid-test", Use = "sig" };
        var secretKey = descriptor.DeserializeKeyMaterial(
            metadata,
            SecretEncodings.Spki,
            spki.WrittenSpan
        );
        return Assert.IsType<OkpSecretKey>(secretKey, exactMatch: false);
    }

    #endregion

    #region PassThroughSecretKeyMaterialProtector

    // Keeps the material as it is, so these tests exercise the descriptor and the algorithm alone; the protection itself
    // is tested with the default protector.
    private sealed class PassThroughSecretKeyMaterialProtector : ISecretKeyMaterialProtector
    {
        public int GetProtectedLength(int plaintextLength) => plaintextLength;

        public int Protect(ReadOnlySpan<byte> plaintext, Span<byte> destination)
        {
            plaintext.CopyTo(destination);
            return plaintext.Length;
        }

        public int GetPlaintextLength(int protectedLength) => protectedLength;

        public int Unprotect(ReadOnlySpan<byte> protectedData, Span<byte> destination)
        {
            protectedData.CopyTo(destination);
            return protectedData.Length;
        }
    }

    #endregion
}
