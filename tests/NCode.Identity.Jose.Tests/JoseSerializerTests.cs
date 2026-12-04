// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.Json;
using Jose;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Disposables;
using NCode.Identity.Jose.Algorithms;
using NCode.Identity.Jose.Credentials;
using NCode.Identity.Jose.Exceptions;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.Keys;
using JoseException = NCode.Identity.Jose.Exceptions.JoseException;

namespace NCode.Identity.Jose.Tests;

public class JoseSerializerTests : BaseTests
{
    private JsonSerializerOptions JsonSerializerOptions { get; } = new(JsonSerializerDefaults.Web);
    private ServiceProvider ServiceProvider { get; }
    private JoseSerializerOptions JoseSerializerOptions { get; } = new();
    private IAlgorithmCollectionProvider AlgorithmCollectionProvider { get; }
    private Mock<JoseSerializer> MockJoseSerializer { get; }
    private JoseSerializer JoseSerializer { get; }

    public JoseSerializerTests()
    {
        var serviceCollection = new ServiceCollection();
        ConfigureServices(serviceCollection);
        ServiceProvider = serviceCollection.BuildServiceProvider();

        AlgorithmCollectionProvider =
            ServiceProvider.GetRequiredService<IAlgorithmCollectionProvider>();
        MockJoseSerializer = CreatePartialMock<JoseSerializer>(
            Options.Create(JoseSerializerOptions),
            AlgorithmCollectionProvider
        );
        JoseSerializer = MockJoseSerializer.Object;
    }

    private static void ConfigureServices(IServiceCollection serviceCollection)
    {
        serviceCollection.AddSecretsLibrary().AddJoseLibrary();
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await ServiceProvider.DisposeAsync();
        await base.DisposeAsyncCore();
    }

    private static (object controlKey, SecretKey secretKey) CreateRandomRsaKey(string keyId)
    {
        var metadata = new KeyMetadata { KeyId = keyId };
        var nativeKey = RSA.Create();
        var secretKey = SecretKeyFactory.CreateRsa(metadata, nativeKey);
        return (nativeKey, secretKey);
    }

    // The ECC control key is handed to jose-jwt, which needs the BCL type matching the operation: an ECDsa to sign a
    // JWS, an ECDiffieHellman to agree a JWE content key. Both are returned live (the caller disposes them), because
    // CreateEcc exports the key material rather than taking ownership, so one instance safely backs both sides.

    private static (object controlKey, SecretKey secretKey) CreateRandomEcdsaKey(
        string keyId,
        ECCurve curve
    )
    {
        var metadata = new KeyMetadata { KeyId = keyId };
        var eccKey = ECDsa.Create(curve);
        var secretKey = SecretKeyFactory.CreateEcc(metadata, eccKey);
        return (eccKey, secretKey);
    }

    private static (object controlKey, SecretKey secretKey) CreateRandomEcdhKey(
        string keyId,
        ECCurve curve
    )
    {
        var metadata = new KeyMetadata { KeyId = keyId };
        var eccKey = ECDiffieHellman.Create(curve);
        var secretKey = SecretKeyFactory.CreateEcc(metadata, eccKey);
        return (eccKey, secretKey);
    }

    private static (object controlKey, SecretKey secretKey) CreateRandomEcdhKey(
        string keyId,
        JweEncryption jweEncryption
    )
    {
        var curve = jweEncryption switch
        {
            JweEncryption.A128GCM => ECCurve.NamedCurves.nistP256,
            JweEncryption.A192GCM => ECCurve.NamedCurves.nistP256,
            JweEncryption.A256GCM => ECCurve.NamedCurves.nistP256,
            JweEncryption.A128CBC_HS256 => ECCurve.NamedCurves.nistP256,
            JweEncryption.A192CBC_HS384 => ECCurve.NamedCurves.nistP384,
            JweEncryption.A256CBC_HS512 => ECCurve.NamedCurves.nistP521,
            _ => throw new ArgumentOutOfRangeException(nameof(jweEncryption), jweEncryption, null),
        };
        return CreateRandomEcdhKey(keyId, curve);
    }

    private static (object controlKey, SecretKey secretKey) CreateRandomSymmetricKey(
        string keyId,
        int bitCount
    )
    {
        var byteCount = bitCount >> 3;
        var bytes = new byte[byteCount];
        RandomNumberGenerator.Fill(bytes);
        var metadata = new KeyMetadata { KeyId = keyId };
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, bytes);
        return (bytes, secretKey);
    }

    private static (object controlKey, SecretKey secretKey) CreateRandomPassword(string keyId)
    {
        var metadata = new KeyMetadata { KeyId = keyId };
        var password = Guid.NewGuid().ToString("N");
        var keyBytes = SecureEncoding.UTF8.GetBytes(password);
        var secretKey = SecretKeyFactory.CreateSymmetric(metadata, keyBytes);
        return (password, secretKey);
    }

    private static (object? controlKey, SecretKey secretKey) CreateRandomKey(
        string keyId,
        JwsAlgorithm jwsAlgorithm
    )
    {
        switch (jwsAlgorithm)
        {
            case JwsAlgorithm.HS256:
                return CreateRandomSymmetricKey(keyId, 256);

            case JwsAlgorithm.HS384:
                return CreateRandomSymmetricKey(keyId, 384);

            case JwsAlgorithm.HS512:
                return CreateRandomSymmetricKey(keyId, 512);

            case JwsAlgorithm.RS256:
            case JwsAlgorithm.RS384:
            case JwsAlgorithm.RS512:
            case JwsAlgorithm.PS256:
            case JwsAlgorithm.PS384:
            case JwsAlgorithm.PS512:
                return CreateRandomRsaKey(keyId);

            case JwsAlgorithm.ES256:
                return CreateRandomEcdsaKey(keyId, ECCurve.NamedCurves.nistP256);

            case JwsAlgorithm.ES384:
                return CreateRandomEcdsaKey(keyId, ECCurve.NamedCurves.nistP384);

            case JwsAlgorithm.ES512:
                return CreateRandomEcdsaKey(keyId, ECCurve.NamedCurves.nistP521);

            default:
                throw new ArgumentOutOfRangeException(nameof(jwsAlgorithm), jwsAlgorithm, null);
        }
    }

    private static (object controlKey, SecretKey secretKey) CreateRandomKey(
        string keyId,
        JweAlgorithm jweAlgorithm,
        JweEncryption jweEncryption
    ) =>
        jweAlgorithm switch
        {
            JweAlgorithm.DIR => CreateRandomSymmetricKey(keyId, GetBitCount(jweEncryption)),
            JweAlgorithm.RSA_OAEP => CreateRandomRsaKey(keyId),
            JweAlgorithm.RSA_OAEP_256 => CreateRandomRsaKey(keyId),
            JweAlgorithm.RSA_OAEP_384 => CreateRandomRsaKey(keyId),
            JweAlgorithm.RSA_OAEP_512 => CreateRandomRsaKey(keyId),
            JweAlgorithm.ECDH_ES => CreateRandomEcdhKey(keyId, jweEncryption),
            JweAlgorithm.ECDH_ES_A128KW => CreateRandomEcdhKey(keyId, jweEncryption),
            JweAlgorithm.ECDH_ES_A192KW => CreateRandomEcdhKey(keyId, jweEncryption),
            JweAlgorithm.ECDH_ES_A256KW => CreateRandomEcdhKey(keyId, jweEncryption),
            JweAlgorithm.PBES2_HS256_A128KW => CreateRandomPassword(keyId),
            JweAlgorithm.PBES2_HS384_A192KW => CreateRandomPassword(keyId),
            JweAlgorithm.PBES2_HS512_A256KW => CreateRandomPassword(keyId),
            JweAlgorithm.A128KW => CreateRandomSymmetricKey(keyId, 128),
            JweAlgorithm.A128GCMKW => CreateRandomSymmetricKey(keyId, 128),
            JweAlgorithm.A192KW => CreateRandomSymmetricKey(keyId, 192),
            JweAlgorithm.A192GCMKW => CreateRandomSymmetricKey(keyId, 192),
            JweAlgorithm.A256KW => CreateRandomSymmetricKey(keyId, 256),
            JweAlgorithm.A256GCMKW => CreateRandomSymmetricKey(keyId, 256),
            _ => throw new ArgumentOutOfRangeException(nameof(jweAlgorithm), jweAlgorithm, null),
        };

    private static int GetBitCount(JweEncryption jweEncryption) =>
        jweEncryption switch
        {
            JweEncryption.A128GCM => 128,
            JweEncryption.A192GCM => 192,
            JweEncryption.A256GCM => 256,
            JweEncryption.A128CBC_HS256 => 256,
            JweEncryption.A192CBC_HS384 => 386,
            JweEncryption.A256CBC_HS512 => 512,
            _ => throw new ArgumentOutOfRangeException(nameof(jweEncryption), jweEncryption, null),
        };

    public static IEnumerable<object?[]> EncodeDecodeJweTestData
    {
        get
        {
            // The library registers no RSA1_5; Decode_WhenJweUsesRsa15_ThrowsJoseInvalidAlgorithmException covers it.
            var algorithmTypes = Enum.GetValues<JweAlgorithm>()
                .Where(algorithmType => algorithmType != JweAlgorithm.RSA1_5);
            var encryptionTypes = Enum.GetValues<JweEncryption>();
            var compressionTypes = new JweCompression?[] { null, JweCompression.DEF };

            foreach (var algorithmType in algorithmTypes)
            foreach (var encryptionType in encryptionTypes)
            foreach (var compressionType in compressionTypes)
                yield return [algorithmType, encryptionType, compressionType];
        }
    }

    private static string[] Expected { get; } = new[] { "b64" };

    [Theory]
    [MemberData(nameof(EncodeDecodeJweTestData))]
    public async Task EncodeAsync_Jwe(
        JweAlgorithm jweAlgorithm,
        JweEncryption jweEncryption,
        JweCompression? jweCompression
    )
    {
        const string keyId = nameof(keyId);

        var (controlKey, secretKey) = CreateRandomKey(keyId, jweAlgorithm, jweEncryption);
        using var disposableNativeKey = controlKey as IDisposable ?? Disposable.Empty;

        var keyManagementAlgorithmCode = JwtSettings.JwaHeaderValue(jweAlgorithm);
        var encryptionAlgorithmCode = JwtSettings.JweHeaderValue(jweEncryption);
        var compressionAlgorithmCode = jweCompression.HasValue
            ? JwtSettings.CompressionHeader(jweCompression.Value)
            : null;

        var originalPayload = new Dictionary<string, object>
        {
            ["key1"] = 1234,
            ["key2"] = 12.34m,
            ["key3"] = "foo",
            ["key4"] = true,
            ["key5"] = DateTimeOffset.Now,
        };

        var originalExtraHeaders = new Dictionary<string, object>
        {
            ["customHeader"] = "customValue",
        };

        if (
            !AlgorithmCollectionProvider.Collection.TryGetKeyManagementAlgorithm(
                keyManagementAlgorithmCode,
                out var keyManagementAlgorithm
            )
        )
            throw new InvalidOperationException();

        if (
            !AlgorithmCollectionProvider.Collection.TryGetAuthenticatedEncryptionAlgorithm(
                encryptionAlgorithmCode,
                out var encryptionAlgorithm
            )
        )
            throw new InvalidOperationException();

        if (
            string.IsNullOrEmpty(compressionAlgorithmCode)
            || !AlgorithmCollectionProvider.Collection.TryGetCompressionAlgorithm(
                compressionAlgorithmCode,
                out var compressionAlgorithm
            )
        )
            compressionAlgorithm = null;

        var encryptingCredentials = new JoseEncryptionCredentials(
            secretKey,
            keyManagementAlgorithm,
            encryptionAlgorithm,
            compressionAlgorithm
        );

        var encryptingOptions = new JoseEncryptionOptions(encryptingCredentials)
        {
            JsonOptions = JsonSerializerOptions,
            ProtectedHeaders = originalExtraHeaders,
        };

        var token = await JoseSerializer
            .CreateEncoder(encryptingOptions)
            .EncodeAsync(originalPayload, CancellationToken.None);

        var originalJson = JsonSerializer.Serialize(
            originalPayload,
            JoseSerializerOptions.JsonSerializerOptions
        );
        var deserializedJson = JWT.Decode(token, controlKey);
        var deserializedHeaders = JWT.Headers(token);
        Assert.Equal(originalJson, deserializedJson);

        var customHeader = Assert.Contains("customHeader", deserializedHeaders);
        Assert.Equal("customValue", customHeader);

        var typHeader = Assert.Contains("typ", deserializedHeaders);
        Assert.Equal("JWT", typHeader);

        var algHeader = Assert.Contains("alg", deserializedHeaders);
        Assert.Equal(keyManagementAlgorithmCode, algHeader);

        var encHeader = Assert.Contains("enc", deserializedHeaders);
        Assert.Equal(encryptionAlgorithmCode, encHeader);

        if (jweCompression is null)
        {
            Assert.DoesNotContain("zip", deserializedHeaders);
        }
        else
        {
            var zipHeader = Assert.Contains("zip", deserializedHeaders);
            Assert.Equal(compressionAlgorithmCode, zipHeader);
        }

        if (secretKey.KeySizeBits > 0)
        {
            var kidHeader = Assert.Contains("kid", deserializedHeaders);
            Assert.Equal(secretKey.KeyId, kidHeader);
        }
        else
        {
            Assert.DoesNotContain("kid", deserializedHeaders);
        }

        var decodedToken = JoseSerializer.Parse(token);
        var decodedPayload = await JoseSerializer.DecodeAsync(
            decodedToken,
            secretKey,
            CancellationToken.None
        );
        var decodedHeaders = decodedToken.Header;
        Assert.Equal(JsonSerializer.Serialize(originalPayload), decodedPayload);
        Assert.Equal(
            JsonSerializer.Serialize(deserializedHeaders),
            JsonSerializer.Serialize(decodedHeaders)
        );

        var deserializedToken = JoseSerializer.Parse(token);
        var deserializedPayload = await JoseSerializer.DeserializeAsync<
            IReadOnlyDictionary<string, object>
        >(deserializedToken, secretKey, CancellationToken.None);
        var deserializedHeaders2 = deserializedToken.Header;
        Assert.Equal(
            JsonSerializer.Serialize(originalPayload),
            JsonSerializer.Serialize(deserializedPayload)
        );
        Assert.Equal(
            JsonSerializer.Serialize(deserializedHeaders),
            JsonSerializer.Serialize(deserializedHeaders2)
        );
    }

    [Theory]
    [MemberData(nameof(EncodeDecodeJweTestData))]
    public async Task Decode_Jwe(
        JweAlgorithm jweAlgorithm,
        JweEncryption jweEncryption,
        JweCompression? jweCompression
    )
    {
        const string keyId = nameof(keyId);
        var (controlKey, secretKey) = CreateRandomKey(keyId, jweAlgorithm, jweEncryption);

        using var disposableNativeKey = controlKey as IDisposable ?? Disposable.Empty;

        var originalPayload = new Dictionary<string, object>
        {
            ["key1"] = 1234,
            ["key2"] = 12.34,
            ["key3"] = "foo",
            ["key4"] = true,
            ["key5"] = DateTimeOffset.Now,
        };
        var originalExtraHeaders = new Dictionary<string, object>
        {
            ["typ"] = "JWT",
            ["kid"] = keyId,
        };
        var jwtSettings = new JwtSettings();
        var originalToken = JWT.Encode(
            originalPayload,
            controlKey,
            jweAlgorithm,
            jweEncryption,
            jweCompression,
            originalExtraHeaders,
            jwtSettings
        );

        var jsonPayload = JWT.Decode(originalToken, controlKey, jwtSettings);
        Assert.Equal(JsonSerializer.Serialize(originalPayload), jsonPayload);

        var parsedToken = JoseSerializer.Parse(originalToken);
        var actualPayload = await JoseSerializer.DeserializeAsync<Dictionary<string, object>>(
            parsedToken,
            secretKey,
            CancellationToken.None
        );
        var header = parsedToken.Header;
        Assert.Equal(originalPayload, actualPayload);

        var headerToVerify = header.Deserialize<Dictionary<string, object?>>(
            JoseSerializerOptions.JsonSerializerOptions
        );
        Assert.NotNull(headerToVerify);

        var typ = Assert.IsType<string>(Assert.Contains("typ", headerToVerify));
        Assert.Equal("JWT", typ);

        var alg = Assert.IsType<string>(Assert.Contains("alg", headerToVerify));
        Assert.Equal(JwtSettings.JwaHeaderValue(jweAlgorithm), alg);

        var enc = Assert.IsType<string>(Assert.Contains("enc", headerToVerify));
        Assert.Equal(JwtSettings.JweHeaderValue(jweEncryption), enc);

        if (jweCompression.HasValue)
        {
            var zip = Assert.IsType<string>(Assert.Contains("zip", headerToVerify));
            Assert.Equal(JwtSettings.CompressionHeader(jweCompression.Value), zip);
        }
        else
        {
            Assert.DoesNotContain("zip", headerToVerify);
        }

        var kid = Assert.IsType<string>(Assert.Contains("kid", headerToVerify));
        Assert.Equal(keyId, kid);
    }

    [Fact]
    public async Task DecodeString_WhenTheJweIsCompressed_ReturnsThePlaintext()
    {
        const string keyId = nameof(keyId);
        const JweAlgorithm jweAlgorithm = JweAlgorithm.A256GCMKW;
        const JweEncryption jweEncryption = JweEncryption.A256GCM;
        var (controlKey, secretKey) = CreateRandomKey(keyId, jweAlgorithm, jweEncryption);

        using var disposableNativeKey = controlKey as IDisposable ?? Disposable.Empty;

        var originalPayload = new string('a', 4096);
        var token = JWT.Encode(
            originalPayload,
            controlKey,
            jweAlgorithm,
            jweEncryption,
            JweCompression.DEF,
            new Dictionary<string, object> { ["kid"] = keyId },
            new JwtSettings()
        );

        var actualPayload = await JoseSerializer.DecodeAsync(
            token,
            secretKey,
            CancellationToken.None
        );

        Assert.Equal(originalPayload, actualPayload);
    }

    [Fact]
    public async Task Decode_WhenJweUsesRsa15_ThrowsJoseInvalidAlgorithmException()
    {
        const string keyId = nameof(keyId);
        var (controlKey, secretKey) = CreateRandomRsaKey(keyId);

        using var disposableNativeKey = controlKey as IDisposable ?? Disposable.Empty;

        var payload = new Dictionary<string, object> { ["sub"] = "alice" };
        var token = JWT.Encode(payload, controlKey, JweAlgorithm.RSA1_5, JweEncryption.A256GCM);
        var parsedToken = JoseSerializer.Parse(token);

        var exception = await Assert.ThrowsAsync<JoseInvalidAlgorithmException>(async () =>
            await JoseSerializer.DecodeAsync(parsedToken, secretKey, CancellationToken.None)
        );

        Assert.Equal(
            "The `RSA1_5` algorithm is not supported for key management.",
            exception.Message
        );
    }

    [Fact]
    public async Task Deserialize_WhenTheJwsIsUnsecured_ThrowsInvalidAlgorithm()
    {
        var token = JWT.Encode(
            new Dictionary<string, object> { ["key1"] = "value" },
            null,
            JwsAlgorithm.none
        );
        var parsedToken = JoseSerializer.Parse(token);
        var (_, secretKey) = CreateRandomSymmetricKey("key-1", 256);

        var exception = await Assert.ThrowsAsync<JoseInvalidAlgorithmException>(async () =>
            await JoseSerializer.DeserializeAsync<Dictionary<string, object>>(
                parsedToken,
                secretKey,
                CancellationToken.None
            )
        );

        Assert.Equal(
            "The `none` algorithm is not supported for digital signatures.",
            exception.Message
        );
    }

    [Fact]
    public void DecodeBase64Url_WhenTheDataIsBase64Url_DecodesIt()
    {
        var expected = RandomNumberGenerator.GetBytes(33);

        using var lease = global::NCode.Identity.Jose.JoseSerializer.DecodeBase64Url(
            BinaryTextEncoding.EncodeToString(expected, BinaryTextFormat.Base64UrlStrict),
            isSensitive: false,
            out var bytes
        );

        Assert.Equal(expected, bytes.ToArray());
    }

    // A length no base64url value has, characters outside the base64url alphabet, and padding, which JOSE omits
    // (RFC 7515 §2), and a final character whose unused bits are not zero.
    [Theory]
    [InlineData("AAAAA")]
    [InlineData("!!!!")]
    [InlineData("AAA+")]
    [InlineData("AAA/")]
    [InlineData("AA==")]
    [InlineData("AAB")]
    [InlineData("AB")]
    public void DecodeBase64Url_WhenTheDataIsNotBase64Url_ThrowsJoseException(string chars)
    {
        var exception = Assert.Throws<JoseException>(() =>
        {
            using var lease = global::NCode.Identity.Jose.JoseSerializer.DecodeBase64Url(
                chars,
                isSensitive: false,
                out _
            );
        });

        Assert.Equal(
            "The JOSE token contains a segment that is not valid base64url.",
            exception.Message
        );
    }

    [Theory]
    [InlineData("!!!!.e30.AAAA")]
    [InlineData("AAAAA.e30.AAAA")]
    public void Parse_WhenTheHeaderIsNotBase64Url_ThrowsJoseException(string token)
    {
        var exception = Assert.Throws<JoseException>(() => JoseSerializer.Parse(token));

        Assert.Equal(
            "The JOSE token contains a segment that is not valid base64url.",
            exception.Message
        );
    }

    // The signature is computed over the token's own segments, so the token passes its signature check and only its
    // payload is malformed.
    [Fact]
    public async Task Decode_WhenTheJwsPayloadIsNotBase64Url_ThrowsJoseException()
    {
        var (controlKey, secretKey) = CreateRandomSymmetricKey("key-1", 256);
        var encodedHeader = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(
                new Dictionary<string, object> { ["alg"] = "HS256", ["kid"] = "key-1" }
            ),
            BinaryTextFormat.Base64UrlStrict
        );
        var signingInput = $"{encodedHeader}.!!!!";
        var signature = HMACSHA256.HashData(
            (byte[])controlKey,
            SecureEncoding.ASCII.GetBytes(signingInput)
        );
        var token =
            $"{signingInput}.{BinaryTextEncoding.EncodeToString(signature, BinaryTextFormat.Base64UrlStrict)}";

        var exception = await Assert.ThrowsAsync<JoseException>(async () =>
            await JoseSerializer.DecodeAsync(
                JoseSerializer.Parse(token),
                secretKey,
                CancellationToken.None
            )
        );

        Assert.Equal(
            "The JOSE token contains a segment that is not valid base64url.",
            exception.Message
        );
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Decode_WhenAJweSegmentIsNotBase64Url_ThrowsJoseException(int segment)
    {
        var (controlKey, secretKey) = CreateRandomSymmetricKey("key-1", 128);
        var token = JWT.Encode(
            "payload",
            controlKey,
            JweAlgorithm.A128KW,
            JweEncryption.A128GCM,
            extraHeaders: new Dictionary<string, object> { ["kid"] = "key-1" }
        );
        var segments = token.Split('.');
        segments[segment] = "!!!!" + segments[segment][4..];
        var tampered = string.Join('.', segments);

        var exception = await Assert.ThrowsAsync<JoseException>(async () =>
            await JoseSerializer.DecodeAsync(
                JoseSerializer.Parse(tampered),
                secretKey,
                CancellationToken.None
            )
        );

        Assert.Equal(
            "The JOSE token contains a segment that is not valid base64url.",
            exception.Message
        );
    }

    public static IEnumerable<object[]> GetEncodeDecodeJwsTestData()
    {
        // The library implements no `none` algorithm (ADR-1282).
        var jwsAlgorithms = Enum.GetValues<JwsAlgorithm>()
            .Where(algorithm => algorithm != JwsAlgorithm.none);
        foreach (var jwsAlgorithm in jwsAlgorithms)
        {
            yield return [jwsAlgorithm, true, false];
            yield return [jwsAlgorithm, true, true];
            yield return [jwsAlgorithm, false, true];
        }
    }

    [Theory]
    [MemberData(nameof(GetEncodeDecodeJwsTestData))]
    public async Task Decode_Jws(JwsAlgorithm jwsAlgorithm, bool encodePayload, bool detachPayload)
    {
        const string keyId = nameof(keyId);

        var (controlKey, secretKey) = CreateRandomKey(keyId, jwsAlgorithm);

        using var disposableNativeKey = controlKey as IDisposable ?? Disposable.Empty;

        var originalPayload = new Dictionary<string, object>
        {
            ["key1"] = 1234,
            ["key2"] = 12.34,
            ["key3"] = "foo",
            ["key4"] = true,
            ["key5"] = DateTimeOffset.Now,
        };

        var originalExtraHeaders = new Dictionary<string, object>
        {
            ["typ"] = "JWT",
            ["kid"] = keyId,
        };

        var jwtSettings = new JwtSettings();
        var jwtOptions = new JwtOptions
        {
            EncodePayload = encodePayload,
            DetachPayload = detachPayload,
        };

        var originalToken = JWT.Encode(
            originalPayload,
            controlKey,
            jwsAlgorithm,
            originalExtraHeaders,
            jwtSettings,
            jwtOptions
        );

        var originalPayloadJson = JsonSerializer.Serialize(
            originalPayload,
            JoseSerializerOptions.JsonSerializerOptions
        );
        var detachedPayload = detachPayload ? originalPayloadJson : null;

        var jsonPayload = JWT.Decode(originalToken, controlKey, jwtSettings, detachedPayload);
        Assert.Equal(JsonSerializer.Serialize(originalPayload), jsonPayload);

        var parsedToken = JoseSerializer.Parse(originalToken);
        JsonElement header;
        if (detachPayload)
        {
            JoseSerializer.VerifyJws(
                parsedToken,
                secretKey,
                originalPayload,
                JsonSerializerOptions
            );
            header = parsedToken.Header;
        }
        else
        {
            var actualPayload = await JoseSerializer.DeserializeAsync<Dictionary<string, object>>(
                parsedToken,
                secretKey,
                CancellationToken.None
            );
            header = parsedToken.Header;
            Assert.Equal(originalPayload, actualPayload);
        }

        var headerToVerify = header.Deserialize<Dictionary<string, object?>>(
            JoseSerializerOptions.JsonSerializerOptions
        );
        Assert.NotNull(headerToVerify);

        var typ = Assert.IsType<string>(Assert.Contains("typ", headerToVerify));
        Assert.Equal("JWT", typ);

        var alg = Assert.IsType<string>(Assert.Contains("alg", headerToVerify));
        Assert.Equal(JwtSettings.JwsHeaderValue(jwsAlgorithm), alg);

        var kid = Assert.IsType<string>(Assert.Contains("kid", headerToVerify));
        Assert.Equal(keyId, kid);
    }

    [Theory]
    [MemberData(nameof(GetEncodeDecodeJwsTestData))]
    public async Task EncodeAsync_Jws(
        JwsAlgorithm jwsAlgorithm,
        bool encodePayload,
        bool detachPayload
    )
    {
        const string keyId = nameof(keyId);

        var (controlKey, secretKey) = CreateRandomKey(keyId, jwsAlgorithm);
        var signatureAlgorithmCode = JwtSettings.JwsHeaderValue(jwsAlgorithm);

        if (
            !AlgorithmCollectionProvider.Collection.TryGetSignatureAlgorithm(
                signatureAlgorithmCode,
                out var signatureAlgorithm
            )
        )
            throw new InvalidOperationException();

        var payload = new Dictionary<string, object> { ["key1"] = "p-value" };
        var extraHeaders = new Dictionary<string, object> { ["header1"] = "h-value" };

        var signingCredentials = new JoseSigningCredentials(secretKey, signatureAlgorithm);

        var signingOptions = new JoseSigningOptions(
            new JoseSignatureOptions(signingCredentials) { ProtectedHeaders = extraHeaders }
        )
        {
            EncodePayload = encodePayload,
            DetachPayload = detachPayload,
            JsonOptions = JsonSerializerOptions,
        };

        var encoder = JoseSerializer.CreateEncoder(signingOptions);
        var token = await encoder.EncodeAsync(payload, CancellationToken.None);

        var json = JsonSerializer.Serialize(payload, JoseSerializerOptions.JsonSerializerOptions);
        var token2 = await encoder.EncodeAsync(json, CancellationToken.None);

        var parsedToken = JoseSerializer.Parse(token);
        var parsedToken2 = JoseSerializer.Parse(token2);
        JsonElement deserializedHeaders;
        if (detachPayload)
        {
            JoseSerializer.VerifyJws(parsedToken, secretKey, payload, JsonSerializerOptions);
            deserializedHeaders = parsedToken.Header;
            JoseSerializer.VerifyJws(parsedToken, secretKey, json);
            var deserializedHeaders2 = parsedToken.Header;

            JoseSerializer.VerifyJws(parsedToken2, secretKey, payload, JsonSerializerOptions);
            var deserializedHeaders3 = parsedToken2.Header;
            JoseSerializer.VerifyJws(parsedToken2, secretKey, json);
            var deserializedHeaders4 = parsedToken2.Header;

            Assert.Equal(
                JsonSerializer.Serialize(deserializedHeaders),
                JsonSerializer.Serialize(deserializedHeaders2)
            );
            Assert.Equal(
                JsonSerializer.Serialize(deserializedHeaders),
                JsonSerializer.Serialize(deserializedHeaders3)
            );
            Assert.Equal(
                JsonSerializer.Serialize(deserializedHeaders),
                JsonSerializer.Serialize(deserializedHeaders4)
            );
        }
        else
        {
            var deserialized = await JoseSerializer.DeserializeAsync<
                IReadOnlyDictionary<string, object>
            >(parsedToken, secretKey, CancellationToken.None);
            deserializedHeaders = parsedToken.Header;
            Assert.Equal(JsonSerializer.Serialize(payload), JsonSerializer.Serialize(deserialized));

            var deserialized2 = await JoseSerializer.DeserializeAsync<
                IReadOnlyDictionary<string, object>
            >(parsedToken2, secretKey, CancellationToken.None);
            var deserializedHeaders2 = parsedToken2.Header;
            Assert.Equal(
                JsonSerializer.Serialize(payload),
                JsonSerializer.Serialize(deserialized2)
            );
            Assert.Equal(
                JsonSerializer.Serialize(deserializedHeaders),
                JsonSerializer.Serialize(deserializedHeaders2)
            );

            var controlPayload = JWT.Decode<Dictionary<string, object>>(token, controlKey);
            Assert.Equal(
                JsonSerializer.Serialize(payload),
                JsonSerializer.Serialize(controlPayload)
            );
        }

        var headerToVerify = deserializedHeaders.Deserialize<Dictionary<string, object?>>(
            JoseSerializerOptions.JsonSerializerOptions
        );
        Assert.NotNull(headerToVerify);

        if (secretKey.KeySizeBits > 0)
        {
            var kidHeader = Assert.Contains("kid", headerToVerify);
            Assert.Equal(secretKey.KeyId, kidHeader);
        }

        if (encodePayload)
        {
            Assert.DoesNotContain("b64", headerToVerify);
            Assert.DoesNotContain("crit", headerToVerify);
        }
        else
        {
            var b64Header = Assert.Contains("b64", headerToVerify);
            Assert.Equal(false, b64Header);

            var criticalHeader = Assert.Contains("crit", headerToVerify);
            Assert.Equal(Expected, criticalHeader);
        }

        var typHeader = Assert.Contains("typ", headerToVerify);
        Assert.Equal("JWT", typHeader);

        var algHeader = Assert.Contains("alg", headerToVerify);
        Assert.Equal(signatureAlgorithmCode, algHeader);
    }
}
