// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NCode.Buffers;
using NCode.Identity.Jose.Algorithms;
using NCode.Identity.Jose.Credentials;
using NCode.Identity.Jose.DPoP;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Jose.Tests.DPoP;

public class DefaultDPoPProofServiceTests : BaseTests
{
    private const string HttpMethod = "POST";
    private const string HttpUri = "https://op.test/token";

    private static DateTimeOffset StartTime { get; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private FakeTimeProvider TimeProvider { get; } = new(StartTime);
    private ServiceProvider ServiceProvider { get; }
    private IAlgorithmCollection AlgorithmCollection { get; }
    private IDPoPProofService ProofService { get; }

    public DefaultDPoPProofServiceTests()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSingleton<TimeProvider>(TimeProvider);
        serviceCollection.AddSecretsLibrary().AddJoseLibrary();
        ServiceProvider = serviceCollection.BuildServiceProvider();

        AlgorithmCollection = ServiceProvider
            .GetRequiredService<IAlgorithmCollectionProvider>()
            .Collection;
        ProofService = ServiceProvider.GetRequiredService<IDPoPProofService>();
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await ServiceProvider.DisposeAsync();
        await base.DisposeAsyncCore();
    }

    #region Scaffolding

    private JoseSigningCredentials CreateCredentials(string algorithmCode)
    {
        Assert.True(AlgorithmCollection.TryGetSignatureAlgorithm(algorithmCode, out var algorithm));
        SecretKey secretKey = algorithmCode.StartsWith("ES", StringComparison.Ordinal)
            ? SecretKeyFactory.CreateEcc(
                new KeyMetadata { KeyId = "dpop" },
                ECDsa.Create(ECCurve.NamedCurves.nistP256)
            )
            : SecretKeyFactory.CreateRsa(new KeyMetadata { KeyId = "dpop" }, RSA.Create(2048));
        return new JoseSigningCredentials(secretKey, algorithm);
    }

    private ValueTask<string> CreateProofAsync(
        JoseSigningCredentials credentials,
        DPoPProofTestOptions options,
        CancellationToken cancellationToken
    ) =>
        ProofService.CreateProofAsync(
            new DPoPProofCreationOptions
            {
                SigningCredentials = credentials,
                HttpMethod = HttpMethod,
                HttpUri = options.HttpUri ?? HttpUri,
                AccessToken = options.AccessToken,
                Nonce = options.Nonce,
            },
            cancellationToken
        );

    private static DPoPProofValidationParameters CreateParameters(
        string httpMethod = HttpMethod,
        string httpUri = HttpUri,
        string? accessToken = null,
        params string[] allowedAlgorithms
    ) =>
        new()
        {
            HttpMethod = httpMethod,
            HttpUri = httpUri,
            AllowedAlgorithms =
                allowedAlgorithms.Length > 0 ? allowedAlgorithms : ["ES256", "PS256"],
            Lifetime = TimeSpan.FromSeconds(60),
            AccessToken = accessToken,
        };

    private static JsonElement DecodeSegment(string proof, int index) =>
        JsonElement.Parse(
            BinaryTextEncoding.DecodeToArray(
                proof.Split('.')[index],
                BinaryTextFormat.Base64UrlStrict
            )
        );

    // Hand-builds an ES256-signed proof so a test can emit headers the service itself never produces.
    private static string BuildEs256Proof(ECDsa ecdsa, object header, object payload)
    {
        var encodedHeader = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(header),
            BinaryTextFormat.Base64UrlStrict
        );
        var encodedPayload = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(payload),
            BinaryTextFormat.Base64UrlStrict
        );
        var signingInput = $"{encodedHeader}.{encodedPayload}";
        var signature = ecdsa.SignData(
            SecureEncoding.ASCII.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation
        );
        return $"{signingInput}.{BinaryTextEncoding.EncodeToString(signature, BinaryTextFormat.Base64UrlStrict)}";
    }

    private static Dictionary<string, object> CreateEcJwk(ECDsa ecdsa, bool includePrivate)
    {
        var parameters = ecdsa.ExportParameters(includePrivateParameters: includePrivate);
        var jwk = new Dictionary<string, object>
        {
            ["kty"] = "EC",
            ["crv"] = "P-256",
            ["x"] = BinaryTextEncoding.EncodeToString(
                parameters.Q.X!,
                BinaryTextFormat.Base64UrlStrict
            ),
            ["y"] = BinaryTextEncoding.EncodeToString(
                parameters.Q.Y!,
                BinaryTextFormat.Base64UrlStrict
            ),
        };
        if (includePrivate)
            jwk["d"] = BinaryTextEncoding.EncodeToString(
                parameters.D!,
                BinaryTextFormat.Base64UrlStrict
            );
        return jwk;
    }

    private static Dictionary<string, object> CreatePayload(DateTimeOffset? issuedAt = null) =>
        new()
        {
            ["htm"] = HttpMethod,
            ["htu"] = HttpUri,
            ["iat"] = (issuedAt ?? StartTime).ToUnixTimeSeconds(),
            ["jti"] = "jti-1",
        };

    private void AssertRejected(
        string proof,
        DPoPProofValidationParameters parameters,
        string expectedFragment
    )
    {
        var valid = ProofService.TryValidateProof(proof, parameters, out var result, out var error);

        Assert.False(valid);
        Assert.Null(result);
        Assert.Contains(expectedFragment, error, StringComparison.Ordinal);
    }

    #endregion

    #region CreateProofAsync Tests

    [Theory]
    [InlineData("ES256")]
    [InlineData("PS256")]
    public async Task CreateProofAsync_WhenValidated_RoundTripsWithThumbprint(string algorithmCode)
    {
        var credentials = CreateCredentials(algorithmCode);

        var proof = await CreateProofAsync(
            credentials,
            new DPoPProofTestOptions { Nonce = "server-nonce" },
            CancellationToken.None
        );

        Assert.True(
            ProofService.TryValidateProof(proof, CreateParameters(), out var result, out var error),
            error
        );
        var header = DecodeSegment(proof, 0);
        var expectedJwk = new Jwk.JsonWebKey(header.GetProperty("jwk"));
        Assert.Equal(algorithmCode, result.Algorithm);
        Assert.Equal(expectedJwk.ComputeThumbprint(), result.JwkThumbprint);
        Assert.False(result.PublicKey.ContainsPrivateKeyMaterial);
        Assert.Equal("server-nonce", result.Nonce);
        Assert.Equal(StartTime, result.IssuedAt);
        Assert.False(string.IsNullOrEmpty(result.Jti));
    }

    [Fact]
    public async Task CreateProofAsync_WhenCalled_EmitsDPoPHeaderAndClaims()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions
            {
                HttpUri = "https://op.test/token?x=1#frag",
                AccessToken = "access-token",
            },
            CancellationToken.None
        );

        var header = DecodeSegment(proof, 0);
        var payload = DecodeSegment(proof, 1);
        Assert.Equal("dpop+jwt", header.GetProperty("typ").GetString());
        Assert.Equal("ES256", header.GetProperty("alg").GetString());
        Assert.False(header.TryGetProperty("kid", out _));
        Assert.False(header.GetProperty("jwk").TryGetProperty("d", out _));
        Assert.Equal(HttpMethod, payload.GetProperty("htm").GetString());
        Assert.Equal(HttpUri, payload.GetProperty("htu").GetString());
        Assert.Equal(StartTime.ToUnixTimeSeconds(), payload.GetProperty("iat").GetInt64());
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(
                SHA256.HashData(SecureEncoding.ASCII.GetBytes("access-token")),
                BinaryTextFormat.Base64UrlStrict
            ),
            payload.GetProperty("ath").GetString()
        );
        Assert.False(payload.TryGetProperty("nonce", out _));
    }

    [Fact]
    public async Task CreateProofAsync_WhenCalledTwice_UsesUniqueJti()
    {
        var credentials = CreateCredentials("ES256");

        var firstProof = await CreateProofAsync(
            credentials,
            new DPoPProofTestOptions(),
            CancellationToken.None
        );
        var secondProof = await CreateProofAsync(
            credentials,
            new DPoPProofTestOptions(),
            CancellationToken.None
        );

        var first = DecodeSegment(firstProof, 1).GetProperty("jti").GetString();
        var second = DecodeSegment(secondProof, 1).GetProperty("jti").GetString();

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task CreateProofAsync_WhenSymmetricKey_Throws()
    {
        Assert.True(AlgorithmCollection.TryGetSignatureAlgorithm("HS256", out var algorithm));
        var secretKey = SecretKeyFactory.CreateSymmetric(
            new KeyMetadata { KeyId = "hmac" },
            RandomNumberGenerator.GetBytes(32)
        );

        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await CreateProofAsync(
                new JoseSigningCredentials(secretKey, algorithm),
                new DPoPProofTestOptions(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateProofAsync_WhenRelativeUri_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await CreateProofAsync(
                CreateCredentials("ES256"),
                new DPoPProofTestOptions { HttpUri = "/token" },
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateProofAsync_WhenAccessTokenIsNotAscii_Throws()
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(async () =>
            await CreateProofAsync(
                CreateCredentials("ES256"),
                new DPoPProofTestOptions { AccessToken = "accéss-token" },
                CancellationToken.None
            )
        );
    }

    #endregion

    #region TryValidateProof Tests

    [Fact]
    public async Task TryValidateProof_WhenAccessTokenMatches_Succeeds()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions { AccessToken = "access-token" },
            CancellationToken.None
        );

        Assert.True(
            ProofService.TryValidateProof(
                proof,
                CreateParameters(accessToken: "access-token"),
                out _,
                out var error
            ),
            error
        );
    }

    [Fact]
    public async Task TryValidateProof_WhenAccessTokenDiffers_Fails()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions { AccessToken = "access-token" },
            CancellationToken.None
        );

        AssertRejected(proof, CreateParameters(accessToken: "other-token"), "'ath'");
    }

    [Fact]
    public async Task TryValidateProof_WhenAccessTokenIsNotAscii_Fails()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions { AccessToken = "acc?ss-token" },
            CancellationToken.None
        );

        AssertRejected(proof, CreateParameters(accessToken: "accéss-token"), "'ath'");
    }

    [Fact]
    public async Task TryValidateProof_WhenRequestUriHasQuery_IgnoresIt()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions(),
            CancellationToken.None
        );

        Assert.True(
            ProofService.TryValidateProof(
                proof,
                CreateParameters(httpUri: "https://op.test/token?x=1"),
                out _,
                out var error
            ),
            error
        );
    }

    [Fact]
    public async Task TryValidateProof_WhenMethodDiffers_Fails()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions(),
            CancellationToken.None
        );

        AssertRejected(proof, CreateParameters(httpMethod: "GET"), "'htm'");
    }

    [Fact]
    public async Task TryValidateProof_WhenUriDiffers_Fails()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions(),
            CancellationToken.None
        );

        AssertRejected(proof, CreateParameters(httpUri: "https://op.test/other"), "'htu'");
    }

    [Fact]
    public async Task TryValidateProof_WhenAlgorithmNotAllowed_Fails()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("PS256"),
            new DPoPProofTestOptions(),
            CancellationToken.None
        );

        AssertRejected(proof, CreateParameters(allowedAlgorithms: "ES256"), "'alg'");
    }

    [Theory]
    [InlineData(-61)]
    [InlineData(61)]
    public void TryValidateProof_WhenOutsideLifetime_Fails(int offsetSeconds)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "ES256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: false),
        };
        var payload = CreatePayload(issuedAt: StartTime.AddSeconds(-offsetSeconds));

        var proof = BuildEs256Proof(ecdsa, header, payload);
        AssertRejected(proof, CreateParameters(), "'iat'");
    }

    [Fact]
    public async Task TryValidateProof_WhenSignatureTampered_Fails()
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions(),
            CancellationToken.None
        );
        var lastDot = proof.LastIndexOf('.');
        var signature = proof[(lastDot + 1)..];
        var tampered = proof[..(lastDot + 1)] + (signature[0] == 'A' ? 'B' : 'A') + signature[1..];

        AssertRejected(tampered, CreateParameters(), "signature");
    }

    // The signature segment is read from the proof, so one that is not base64url is a signature the proof does not
    // carry.
    [Theory]
    [InlineData("!!!!")]
    [InlineData("AAAAA")]
    [InlineData("AA==")]
    public async Task TryValidateProof_WhenSignatureIsNotBase64Url_Fails(string signature)
    {
        var proof = await CreateProofAsync(
            CreateCredentials("ES256"),
            new DPoPProofTestOptions(),
            CancellationToken.None
        );
        var lastDot = proof.LastIndexOf('.');

        AssertRejected(proof[..(lastDot + 1)] + signature, CreateParameters(), "signature");
    }

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("a.b.c.d.e")]
    [InlineData("!!!.@@@.###")]
    public void TryValidateProof_WhenMalformed_Fails(string proof)
    {
        Assert.False(
            ProofService.TryValidateProof(proof, CreateParameters(), out _, out var error)
        );
        Assert.NotNull(error);
    }

    [Fact]
    public void TryValidateProof_WhenWrongTyp_Fails()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "JWT",
            ["alg"] = "ES256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: false),
        };

        AssertRejected(
            BuildEs256Proof(ecdsa, header, CreatePayload()),
            CreateParameters(),
            "'typ'"
        );
    }

    [Fact]
    public void TryValidateProof_WhenCritHeader_Fails()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "ES256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: false),
            ["crit"] = new[] { "exp" },
        };

        AssertRejected(
            BuildEs256Proof(ecdsa, header, CreatePayload()),
            CreateParameters(),
            "'crit'"
        );
    }

    [Fact]
    public void TryValidateProof_WhenJwkHasPrivateKey_Fails()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "ES256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: true),
        };

        AssertRejected(
            BuildEs256Proof(ecdsa, header, CreatePayload()),
            CreateParameters(),
            "private key material"
        );
    }

    [Fact]
    public void TryValidateProof_WhenUnknownKeyTypeCarriesPrivateMember_ReportsUnsupportedKeyType()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "ES256",
            ["jwk"] = new Dictionary<string, object> { ["kty"] = "XYZ", ["d"] = "AAAA" },
        };

        AssertRejected(
            BuildEs256Proof(ecdsa, header, CreatePayload()),
            CreateParameters(),
            "'XYZ' is not supported"
        );
    }

    [Fact]
    public void TryValidateProof_WhenSymmetricAlgorithmAllowed_StillFails()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "HS256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: false),
        };

        AssertRejected(
            BuildEs256Proof(ecdsa, header, CreatePayload()),
            CreateParameters(allowedAlgorithms: "HS256"),
            "'alg'"
        );
    }

    [Fact]
    public void TryValidateProof_WhenAlgorithmDoesNotMatchKeyType_Fails()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "PS256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: false),
        };

        AssertRejected(
            BuildEs256Proof(ecdsa, header, CreatePayload()),
            CreateParameters(),
            "does not match"
        );
    }

    [Fact]
    public void TryValidateProof_WhenRsaKeyTooSmall_Fails()
    {
        using var rsa = RSA.Create(1024);
        var parameters = rsa.ExportParameters(includePrivateParameters: false);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "RS256",
            ["jwk"] = new Dictionary<string, object>
            {
                ["kty"] = "RSA",
                ["n"] = BinaryTextEncoding.EncodeToString(
                    parameters.Modulus!,
                    BinaryTextFormat.Base64UrlStrict
                ),
                ["e"] = BinaryTextEncoding.EncodeToString(
                    parameters.Exponent!,
                    BinaryTextFormat.Base64UrlStrict
                ),
            },
        };
        var encodedHeader = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(header),
            BinaryTextFormat.Base64UrlStrict
        );
        var encodedPayload = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(CreatePayload()),
            BinaryTextFormat.Base64UrlStrict
        );
        var signingInput = $"{encodedHeader}.{encodedPayload}";
        var signature = rsa.SignData(
            SecureEncoding.ASCII.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        var proof =
            $"{signingInput}.{BinaryTextEncoding.EncodeToString(signature, BinaryTextFormat.Base64UrlStrict)}";

        AssertRejected(proof, CreateParameters(allowedAlgorithms: "RS256"), "key size");
    }

    [Fact]
    public void TryValidateProof_WhenJtiMissing_Fails()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var header = new Dictionary<string, object>
        {
            ["typ"] = "dpop+jwt",
            ["alg"] = "ES256",
            ["jwk"] = CreateEcJwk(ecdsa, includePrivate: false),
        };
        var payload = CreatePayload();
        payload.Remove("jti");

        AssertRejected(BuildEs256Proof(ecdsa, header, payload), CreateParameters(), "'jti'");
    }

    #endregion
}
