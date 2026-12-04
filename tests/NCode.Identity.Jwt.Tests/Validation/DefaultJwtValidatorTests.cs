// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Buffers;
using NCode.Collections.Providers;
using NCode.Identity.Jose;
using NCode.Identity.Jose.Algorithms;
using NCode.Identity.Jose.Credentials;
using NCode.Identity.Json;
using NCode.Identity.Jwt.Encoding;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.RemoteKeys;
using NCode.PropertyBag;

namespace NCode.Identity.Jwt.Validation;

public sealed class DefaultJwtValidatorTests : IAsyncLifetime, IDisposable
{
    private const string Issuer = "https://issuer.example";

    private DateTimeOffset UtcNow { get; } = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
    private ServiceProvider ServiceProvider { get; }
    private RSA ClientRsa { get; } = RSA.Create(2048);
    private RSA ServerRsa { get; } = RSA.Create(2048);

    public DefaultJwtValidatorTests()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSingleton<TimeProvider>(new FakeTimeProvider(UtcNow));
        serviceCollection.AddSecretsLibrary().AddJoseLibrary().AddJwtLibrary();
        // A viable unsecured algorithm, so the validator's refusal of "none" is proven by its name rule alone.
        serviceCollection.TryAddEnumerable(
            ServiceDescriptor.Singleton<
                ICollectionDataSource<Algorithm>,
                UnsecuredAlgorithmDataSource
            >()
        );
        ServiceProvider = serviceCollection.BuildServiceProvider();

        SigningKey = CreateRsaKey("client-sig", ClientRsa, use: null, algorithm: null);
        EncryptionKey = CreateRsaKey("server-enc", ServerRsa, use: null, algorithm: null);
    }

    private IJwtEncoder Encoder => ServiceProvider.GetRequiredService<IJwtEncoder>();
    private IJwtValidator Validator => ServiceProvider.GetRequiredService<IJwtValidator>();
    private IJoseSerializer JoseSerializer => ServiceProvider.GetRequiredService<IJoseSerializer>();

    private IAlgorithmCollection Algorithms =>
        ServiceProvider.GetRequiredService<IAlgorithmCollectionProvider>().Collection;

    private MockRepository MockRepository { get; } = new(MockBehavior.Strict);

    private SecretKey SigningKey { get; }
    private SecretKey EncryptionKey { get; }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await ServiceProvider.DisposeAsync();

    public void Dispose()
    {
        ClientRsa.Dispose();
        ServerRsa.Dispose();
        MockRepository.Verify();
    }

    private SecretKey CreateRsaKey(string keyId, RSA rsa, string? use, string? algorithm) =>
        CreateRsaKey(
            rsa,
            new KeyMetadata
            {
                KeyId = keyId,
                Use = use,
                Algorithm = algorithm,
            }
        );

    private SecretKey CreateRsaKey(RSA rsa, KeyMetadata metadata) =>
        ServiceProvider.GetRequiredService<ISecretKeyFactory>().CreateRsa(metadata, rsa);

    private SecretKey CreateRemoteDecryptionKey(IRemoteKeyProvider provider, string keyId) =>
        ServiceProvider
            .GetRequiredService<ISecretKeyFactory>()
            .CreateRsaRemote(
                new KeyMetadata { KeyId = keyId, Use = SecretKeyUses.Encryption },
                ClientRsa.ExportSubjectPublicKeyInfo(),
                new RemoteKeyBinding
                {
                    Provider = provider,
                    Reference = new RemoteKeyReference(
                        RemoteKeyProviderNames.AwsKms,
                        $"arn:aws:kms:eu-west-1:111122223333:key/{keyId}"
                    ),
                    Algorithm = new RemoteDecryptionAlgorithm
                    {
                        Provider = RemoteKeyProviderNames.AwsKms,
                        Algorithm = AlgorithmCodes.KeyManagement.RsaOaep256,
                        SecretType = "rsa",
                        KeySizeBits = 2048,
                        KeySpec = "RSA_2048",
                        EncryptionAlgorithm = "RSAES_OAEP_SHA_256",
                    },
                }
            );

    private SecretKey CreateCertificateKey(
        DateTimeOffset notBefore,
        DateTimeOffset notAfter,
        DateTimeOffset? expiresWhen = null
    )
    {
        var request = new CertificateRequest(
            "CN=client",
            ClientRsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        using var certificate = request.CreateSelfSigned(notBefore, notAfter);
        return ServiceProvider
            .GetRequiredService<ISecretKeyFactory>()
            .Create(
                new KeyMetadata { KeyId = "client-cert", ExpiresWhen = expiresWhen },
                certificate
            );
    }

    private JoseSigningCredentials CreateSigningCredentials(
        SecretKey secretKey,
        string algorithmCode = AlgorithmCodes.DigitalSignature.RsaSha256
    ) =>
        Algorithms.TryGetSignatureAlgorithm(algorithmCode, out var algorithm)
            ? new JoseSigningCredentials(secretKey, algorithm)
            : throw new InvalidOperationException(algorithmCode);

    private JoseEncryptionCredentials CreateEncryptionCredentials(
        string keyManagementCode = AlgorithmCodes.KeyManagement.RsaOaep256,
        string contentEncryptionCode = AlgorithmCodes.AuthenticatedEncryption.Aes128CbcHmacSha256,
        string? compressionCode = null
    )
    {
        if (!Algorithms.TryGetKeyManagementAlgorithm(keyManagementCode, out var keyManagement))
            throw new InvalidOperationException(keyManagementCode);

        if (
            !Algorithms.TryGetAuthenticatedEncryptionAlgorithm(
                contentEncryptionCode,
                out var contentEncryption
            )
        )
            throw new InvalidOperationException(contentEncryptionCode);

        CompressionAlgorithm? compression = null;
        if (
            compressionCode is not null
            && !Algorithms.TryGetCompressionAlgorithm(compressionCode, out compression)
        )
            throw new InvalidOperationException(compressionCode);

        return new JoseEncryptionCredentials(
            EncryptionKey,
            keyManagement,
            contentEncryption,
            compression
        );
    }

    private ValueTask<string> EncodeTokenAsync(
        JoseSigningCredentials? signingCredentials,
        JoseEncryptionCredentials? encryptionCredentials,
        CancellationToken cancellationToken
    ) =>
        Encoder.EncodeAsync(
            new JwtEncodingParameters
            {
                SigningCredentials = signingCredentials,
                EncryptionCredentials = encryptionCredentials,
                Issuer = Issuer,
                IssuedAt = UtcNow,
                NotBefore = UtcNow,
                Expires = UtcNow.AddMinutes(5),
            },
            cancellationToken
        );

    private ValueTask<string> EncryptContentAsync(
        string content,
        CancellationToken cancellationToken
    )
    {
        var options = new JoseEncryptionOptions(CreateEncryptionCredentials())
        {
            ProtectedHeaders = new Dictionary<string, object>
            {
                [JoseClaimNames.Header.Cty] = JoseTokenTypes.Jwt,
            },
        };

        return JoseSerializer.CreateEncoder(options).EncodeAsync(content, cancellationToken);
    }

    private static string CreateUnsecuredToken()
    {
        static string Encode(string json) =>
            BinaryTextEncoding.EncodeToString(
                SecureEncoding.UTF8.GetBytes(json),
                BinaryTextFormat.Base64UrlStrict
            );

        var header = Encode("{\"alg\":\"none\",\"typ\":\"JWT\"}");
        var payload = Encode($"{{\"iss\":\"{Issuer}\",\"sub\":\"attacker\"}}");
        return $"{header}.{payload}.";
    }

    private async ValueTask<JwtValidationResult> ValidateAsync(
        string token,
        Action<JwtValidationParameters> configure,
        CancellationToken cancellationToken
    )
    {
        var parameters = new JwtValidationParameters();
        configure(parameters);
        return await Validator.ValidateAsync(token, parameters, cancellationToken);
    }

    private sealed class PermissiveNoneSignatureAlgorithm : SignatureAlgorithm
    {
        public override string Code => AlgorithmCodes.DigitalSignature.None;

        public override IReadOnlyList<AlgorithmKeyType> KeyTypes { get; } =
        [new(typeof(SecretKey), [])];

        public override HashAlgorithmName HashAlgorithmName => default;

        public override int GetSignatureSizeBytes(int keySizeBits) => 0;

        public override bool TrySign(
            SecretKey secretKey,
            ReadOnlySpan<byte> inputData,
            Span<byte> signature,
            out int bytesWritten
        )
        {
            bytesWritten = 0;
            return true;
        }

        public override bool Verify(
            SecretKey secretKey,
            ReadOnlySpan<byte> inputData,
            ReadOnlySpan<byte> signature
        ) => signature.Length == 0;
    }

    private sealed class UnsecuredAlgorithmDataSource : ICollectionDataSource<Algorithm>
    {
        public IEnumerable<Algorithm> Collection { get; } =
        [new PermissiveNoneSignatureAlgorithm()];

        public IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }

    #region ValidateAsync Tests

    [Fact]
    public async Task ValidateAsync_WhenSignedJws_Succeeds()
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
        var decodedJwt = Assert.IsType<DecodedJwt>(result.DecodedJwt);
        Assert.Same(SigningKey, decodedJwt.SigningKey);
        Assert.Null(decodedJwt.EncryptionHeader);
        Assert.Null(decodedJwt.DecryptionKey);
    }

    [Theory]
    [InlineData(-60, 60)]
    [InlineData(1, 60)]
    [InlineData(-60, -1)]
    public async Task ValidateAsync_WhenCertificateIsActiveOrWithinClockSkew_Succeeds(
        int notBeforeMinutes,
        int notAfterMinutes
    )
    {
        // The default clock skew is five minutes, so a certificate a minute from either edge of its validity is active.
        var certificateKey = CreateCertificateKey(
            UtcNow.AddMinutes(notBeforeMinutes),
            UtcNow.AddMinutes(notAfterMinutes)
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(certificateKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([certificateKey]).ValidateCertificateLifeTime(),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(60, 120, "not valid before")]
    [InlineData(-120, -60, "not valid after")]
    public async Task ValidateAsync_WhenCertificateIsOutsideItsValidity_Fails(
        int notBeforeMinutes,
        int notAfterMinutes,
        string expectedMessage
    )
    {
        // The key's own expiry lies ahead, so the key is tried and the certificate's validity is what refuses it.
        var certificateKey = CreateCertificateKey(
            UtcNow.AddMinutes(notBeforeMinutes),
            UtcNow.AddMinutes(notAfterMinutes),
            expiresWhen: UtcNow.AddDays(1)
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(certificateKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([certificateKey]).ValidateCertificateLifeTime(),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains(expectedMessage, result.Exception.Message, StringComparison.Ordinal);
        Assert.Equal(JwtValidationFailureCodes.InvalidCertificate, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenUnsecuredJws_Fails()
    {
        var token = CreateUnsecuredToken();

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains("none", result.Exception.Message, StringComparison.Ordinal);
        Assert.Equal(JwtValidationFailureCodes.AlgorithmNotPermitted, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenUnsecuredJws_CarriesAChildOfTheParametersBag()
    {
        JwtValidationParameters? parameters = null;

        var result = await ValidateAsync(
            CreateUnsecuredToken(),
            x =>
            {
                parameters = x;
                x.UseValidationKeys([SigningKey]);
            },
            CancellationToken.None
        );

        Assert.NotNull(parameters);
        Assert.Same(
            parameters.PropertyBag,
            Assert.IsType<LayeredPropertyBag>(result.PropertyBag).Parent
        );
    }

    [Fact]
    public async Task ValidateAsync_WhenUnsecuredJwsAndEmptyKey_Fails()
    {
        var emptyKey = ServiceProvider.GetRequiredService<ISecretKeyFactory>().Empty;
        var token = CreateUnsecuredToken();

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([emptyKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task ValidateAsync_WhenNestedJwt_DecryptsWithDecryptionKeysAndVerifiesWithValidationKeys()
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
        var decodedJwt = Assert.IsType<DecodedJwt>(result.DecodedJwt);
        Assert.Same(SigningKey, decodedJwt.SigningKey);
        Assert.Same(EncryptionKey, decodedJwt.DecryptionKey);
        Assert.Equal(
            AlgorithmCodes.DigitalSignature.RsaSha256,
            decodedJwt.Header.GetProperty(JoseClaimNames.Header.Alg).GetString()
        );
        var encryptionHeader = Assert.NotNull(decodedJwt.EncryptionHeader);
        Assert.Equal(
            AlgorithmCodes.KeyManagement.RsaOaep256,
            encryptionHeader.GetProperty(JoseClaimNames.Header.Alg).GetString()
        );
        Assert.Equal(Issuer, decodedJwt.Payload.GetProperty("iss").GetString());
    }

    [Fact]
    public async Task ValidateAsync_WhenNestedJwtWithoutDecryptionKeys_Fails()
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey, EncryptionKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains("decryption keys", result.Exception.Message, StringComparison.Ordinal);
        Assert.Equal(JwtValidationFailureCodes.InvalidToken, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenEncryptedWithoutSignature_Fails()
    {
        var token = await EncodeTokenAsync(
            signingCredentials: null,
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains("Nested JWT", result.Exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateAsync_WhenNestedJwtEnclosesEncryptedToken_Fails()
    {
        var innerToken = await EncodeTokenAsync(
            signingCredentials: null,
            CreateEncryptionCredentials(),
            CancellationToken.None
        );
        var token = await EncryptContentAsync(innerToken, CancellationToken.None);

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains("JWS", result.Exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateAsync_WhenNestedJwtEnclosesUnsecuredJws_Fails()
    {
        var token = await EncryptContentAsync(CreateUnsecuredToken(), CancellationToken.None);

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains("none", result.Exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidateAsync_WhenJsonSerialization_Fails()
    {
        var options = new JoseSigningOptions(CreateSigningCredentials(SigningKey))
        {
            Format = JoseSerializationFormat.Flattened,
        };
        var token = await JoseSerializer
            .CreateEncoder(options)
            .EncodeAsync(
                new Dictionary<string, object> { ["iss"] = Issuer },
                CancellationToken.None
            );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Contains("compact", result.Exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new[] { AlgorithmCodes.DigitalSignature.RsaSha256 }, true)]
    [InlineData(new[] { AlgorithmCodes.DigitalSignature.RsaSsaPssSha256 }, false)]
    [InlineData(new string[0], false)]
    public async Task ValidateAsync_WhenSignatureAlgorithmsSet_PermitsOnlyThoseNamed(
        string[] permitted,
        bool expected
    )
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x =>
            {
                x.UseValidationKeys([SigningKey]);
                x.ValidSignatureAlgorithms = permitted;
            },
            CancellationToken.None
        );

        Assert.Equal(expected, result.IsValid);
    }

    [Theory]
    [InlineData(new[] { AlgorithmCodes.KeyManagement.RsaOaep256 }, true)]
    [InlineData(new[] { AlgorithmCodes.KeyManagement.RsaOaep }, false)]
    [InlineData(new string[0], false)]
    public async Task ValidateAsync_WhenKeyManagementAlgorithmsSet_PermitsOnlyThoseNamed(
        string[] permitted,
        bool expected
    )
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x =>
            {
                x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]);
                x.ValidKeyManagementAlgorithms = permitted;
            },
            CancellationToken.None
        );

        Assert.Equal(expected, result.IsValid);
    }

    [Theory]
    [InlineData(new[] { AlgorithmCodes.AuthenticatedEncryption.Aes128CbcHmacSha256 }, true)]
    [InlineData(new[] { AlgorithmCodes.AuthenticatedEncryption.Aes256Gcm }, false)]
    public async Task ValidateAsync_WhenContentEncryptionAlgorithmsSet_PermitsOnlyThoseNamed(
        string[] permitted,
        bool expected
    )
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x =>
            {
                x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]);
                x.ValidContentEncryptionAlgorithms = permitted;
            },
            CancellationToken.None
        );

        Assert.Equal(expected, result.IsValid);
    }

    [Theory]
    [InlineData(
        AlgorithmCodes.Compression.Deflate,
        new[] { AlgorithmCodes.Compression.Deflate },
        true
    )]
    [InlineData(AlgorithmCodes.Compression.Deflate, new string[0], false)]
    [InlineData(null, new string[0], true)]
    public async Task ValidateAsync_WhenCompressionAlgorithmsSet_PermitsOnlyThoseNamed(
        string? compression,
        string[] permitted,
        bool expected
    )
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(compressionCode: compression),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x =>
            {
                x.UseValidationKeys([SigningKey]).UseDecryptionKeys([EncryptionKey]);
                x.ValidCompressionAlgorithms = permitted;
            },
            CancellationToken.None
        );

        Assert.Equal(expected, result.IsValid);
    }

    [Fact]
    public async Task ValidateAsync_WhenSignatureAlgorithmIsNotPermitted_FailsWithAlgorithmNotPermitted()
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x =>
            {
                x.UseValidationKeys([SigningKey]);
                x.ValidSignatureAlgorithms = [AlgorithmCodes.DigitalSignature.RsaSsaPssSha256];
            },
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Equal(JwtValidationFailureCodes.AlgorithmNotPermitted, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenNoDecryptionKeyDecrypts_FailsWithDecryptionFailed()
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([SigningKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.IsType<JwtDecodeException>(result.Exception);
        Assert.Equal(JwtValidationFailureCodes.DecryptionFailed, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenKeyDeclaresAnotherUse_DoesNotVerifyWithIt()
    {
        var encryptionOnlyKey = CreateRsaKey(
            "client-enc",
            ClientRsa,
            SecretKeyUses.Encryption,
            algorithm: null
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([encryptionOnlyKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.IsType<JwtSecretKeyNotFoundException>(result.Exception);
        Assert.Equal(JwtValidationFailureCodes.KeyNotFound, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenKeyDeclaresAnotherAlgorithm_DoesNotVerifyWithIt()
    {
        var pssOnlyKey = CreateRsaKey(
            "client-ps256",
            ClientRsa,
            use: null,
            AlgorithmCodes.DigitalSignature.RsaSsaPssSha256
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([pssOnlyKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.IsType<JwtSecretKeyNotFoundException>(result.Exception);
    }

    [Fact]
    public async Task ValidateAsync_WhenTheCertificateKeyExpiredPastTheClockSkew_IsNotTried()
    {
        // A certificate key expires with its certificate, so one that expired beyond the clock skew is never tried,
        // whatever the certificate requirement would say.
        var certificateKey = CreateCertificateKey(UtcNow.AddMinutes(-120), UtcNow.AddMinutes(-60));
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(certificateKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([certificateKey]).ValidateCertificateLifeTime(),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Equal(JwtValidationFailureCodes.KeyNotFound, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenTheKeyExpiredWithinTheClockSkew_StillVerifiesWithIt()
    {
        var justExpiredKey = CreateRsaKey(
            ClientRsa,
            new KeyMetadata { KeyId = "client-just-expired", ExpiresWhen = UtcNow.AddMinutes(-1) }
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([justExpiredKey]),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateAsync_WhenTheKeyHasExpired_DoesNotVerifyWithIt()
    {
        // The key expired beyond the clock skew, so a token it signed, however fresh, is refused: a key verifies only
        // within its validity window (ADR-1403).
        var expiredKey = CreateRsaKey(
            ClientRsa,
            new KeyMetadata { KeyId = "client-expired", ExpiresWhen = UtcNow.AddMinutes(-6) }
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([expiredKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.IsType<JwtSecretKeyNotFoundException>(result.Exception);
        Assert.Equal(JwtValidationFailureCodes.KeyNotFound, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_WhenTheKeyIsRetiredButNotExpired_VerifiesWithIt()
    {
        // A retired key signs nothing more but still verifies what it signed until it expires (ADR-1403).
        var retiredKey = CreateRsaKey(
            ClientRsa,
            new KeyMetadata
            {
                KeyId = "client-retired",
                RetiresWhen = UtcNow.AddDays(-1),
                ExpiresWhen = UtcNow.AddSeconds(1),
            }
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            encryptionCredentials: null,
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([retiredKey]),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateAsync_WhenTheDecryptionKeyHasExpired_FailsWithDecryptionFailed()
    {
        var expiredKey = CreateRsaKey(
            ServerRsa,
            new KeyMetadata { KeyId = "server-expired", ExpiresWhen = UtcNow.AddMinutes(-6) }
        );
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([expiredKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.IsType<JwtSecretKeyNotFoundException>(result.Exception);
    }

    [Fact]
    public async Task ValidateAsync_JweHeaderNamesAHeldKid_TriesOnlyThatKey()
    {
        var provider = MockRepository.Create<IRemoteKeyProvider>();
        provider
            .Setup(x =>
                x.DecryptAsync(
                    It.IsAny<RemoteDecryptionRequest>(),
                    It.IsAny<Memory<byte>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(() => ValueTask.FromException<int>(new CryptographicException("refused")))
            .Verifiable(Times.Never());
        var remoteKey = CreateRemoteDecryptionKey(provider.Object, "remote-enc");
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([remoteKey, EncryptionKey]),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
        var decodedJwt = Assert.IsType<DecodedJwt>(result.DecodedJwt);
        Assert.Same(EncryptionKey, decodedJwt.DecryptionKey);
    }

    [Fact]
    public async Task ValidateAsync_JweHeaderNamesAHeldKidThatDoesNotDecrypt_DoesNotTryTheOtherKeys()
    {
        using var otherRsa = RSA.Create(2048);
        var namedKey = CreateRsaKey("server-enc", otherRsa, use: null, algorithm: null);
        var holderKey = CreateRsaKey("server-other", ServerRsa, use: null, algorithm: null);
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([namedKey, holderKey]),
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Equal(JwtValidationFailureCodes.DecryptionFailed, result.FailureCode);
    }

    [Fact]
    public async Task ValidateAsync_JweHeaderNamesAnUnknownKid_TriesEveryKey()
    {
        var provider = MockRepository.Create<IRemoteKeyProvider>();
        provider
            .Setup(x =>
                x.DecryptAsync(
                    It.IsAny<RemoteDecryptionRequest>(),
                    It.IsAny<Memory<byte>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(() => ValueTask.FromException<int>(new CryptographicException("refused")))
            .Verifiable();
        var remoteKey = CreateRemoteDecryptionKey(provider.Object, "remote-enc");
        var otherKey = CreateRsaKey("server-other", ServerRsa, use: null, algorithm: null);
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var result = await ValidateAsync(
            token,
            x => x.UseValidationKeys([SigningKey]).UseDecryptionKeys([remoteKey, otherKey]),
            CancellationToken.None
        );

        Assert.True(result.IsValid);
        var decodedJwt = Assert.IsType<DecodedJwt>(result.DecodedJwt);
        Assert.Same(otherKey, decodedJwt.DecryptionKey);
    }

    #endregion

    #region Encode Tests

    [Fact]
    public async Task Encode_WhenSignedAndEncrypted_MarksEnclosingJweAsJwt()
    {
        var token = await EncodeTokenAsync(
            CreateSigningCredentials(SigningKey),
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var header = JoseSerializer.Parse(token).Header;

        Assert.True(header.TryGetPropertyValue<string>(JoseClaimNames.Header.Cty, out var cty));
        Assert.Equal(JoseTokenTypes.Jwt, cty);
    }

    [Fact]
    public async Task Encode_WhenOnlyEncrypted_OmitsContentType()
    {
        var token = await EncodeTokenAsync(
            signingCredentials: null,
            CreateEncryptionCredentials(),
            CancellationToken.None
        );

        var header = JoseSerializer.Parse(token).Header;

        Assert.False(header.TryGetProperty(JoseClaimNames.Header.Cty, out _));
    }

    #endregion
}
