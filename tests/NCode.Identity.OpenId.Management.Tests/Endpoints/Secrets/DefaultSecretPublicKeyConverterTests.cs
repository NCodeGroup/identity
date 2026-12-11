// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Jose;
using NCode.Jose.JsonWebKeys;
using NCode.Secrets;
using NCode.Secrets.KeyMaterial;
using NCode.Secrets.Keys;
using NCode.Secrets.KeyTypes;

namespace NCode.Identity.OpenId.Management.Endpoints.Secrets;

// See ADR-1235.
public sealed class DefaultSecretPublicKeyConverterTests : IAsyncLifetime
{
    private const string KeyId = "kid-1";

    private MockRepository MockRepository { get; }
    private Mock<ISecretSerializer> MockSecretSerializer { get; }
    private ServiceProvider ServiceProvider { get; }
    private ISecretKeyFactory SecretKeyFactory { get; }
    private DefaultSecretPublicKeyConverter Converter { get; }

    public DefaultSecretPublicKeyConverterTests()
    {
        MockRepository = new MockRepository(MockBehavior.Strict);
        MockSecretSerializer = MockRepository.Create<ISecretSerializer>();

        // Resolve the real key factory, key type catalog and JSON Web Key projection catalog, so the converter
        // exports the PEM through the descriptors and the JWK through the projections the server registers; only the
        // serializer is mocked.
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSecretsLibrary().AddJoseLibrary();
        ServiceProvider = serviceCollection.BuildServiceProvider();

        SecretKeyFactory = ServiceProvider.GetRequiredService<ISecretKeyFactory>();

        Converter = new DefaultSecretPublicKeyConverter(
            MockSecretSerializer.Object,
            ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>(),
            ServiceProvider.GetRequiredService<IJsonWebKeyProjectionCatalog>()
        );
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        MockRepository.Verify();
        await ServiceProvider.DisposeAsync();
    }

    private static PersistedSecret CreatePersistedSecret(
        string secretType,
        string secretEncoding,
        int keySizeBits,
        string? publicKey = null
    ) =>
        new PersistedSecretBuilder
        {
            KeyId = KeyId,
            Use = "sig",
            Algorithm = "RS256",
            SecretType = secretType,
            SecretEncoding = secretEncoding,
            KeySizeBits = keySizeBits,
            EncodedValue = "encoded",
            PublicKey = publicKey,
        }.Build();

    private static KeyMetadata CreateMetadata() =>
        new()
        {
            KeyId = KeyId,
            Use = "sig",
            Algorithm = "RS256",
        };

    #region Convert Tests

    // See ADR-1268.
    [Fact]
    public void Convert_PrivateKeyWithStoredPublicKey_ReturnsPublicJwk()
    {
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(includePrivateParameters: false);
        var secretKey = SecretKeyFactory.CreateRsa(CreateMetadata(), rsa);
        var secret = CreatePersistedSecret(
            SecretTypes.Rsa,
            SecretEncodings.Pkcs8,
            2048,
            publicKey: "spki"
        );

        MockSecretSerializer
            .Setup(x => x.DeserializePublicSecret(secret))
            .Returns(secretKey)
            .Verifiable();

        var resource = Converter.Convert(secret);

        Assert.NotNull(resource);
        Assert.Equal(secret.SecretId, resource.SecretId);
        Assert.Equal(secret.SecretType, resource.SecretType);
        Assert.Equal("RSA", resource.Jwk.GetProperty("kty").GetString());
        Assert.Equal(KeyId, resource.Jwk.GetProperty("kid").GetString());
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(
                parameters.Modulus!,
                BinaryTextFormat.Base64UrlStrict
            ),
            resource.Jwk.GetProperty("n").GetString()
        );
        Assert.Equal(
            BinaryTextEncoding.EncodeToString(
                parameters.Exponent!,
                BinaryTextFormat.Base64UrlStrict
            ),
            resource.Jwk.GetProperty("e").GetString()
        );
        Assert.False(resource.Jwk.TryGetProperty("d", out _));
        Assert.StartsWith("-----BEGIN PUBLIC KEY-----", resource.Pem, StringComparison.Ordinal);
    }

    // See ADR-1268.
    [Fact]
    public void Convert_PrivateKeyWithoutStoredPublicKey_ReturnsNull()
    {
        var secret = CreatePersistedSecret(SecretTypes.Rsa, SecretEncodings.Pkcs8, 2048);

        var resource = Converter.Convert(secret);

        Assert.Null(resource);
    }

    // See ADR-1268.
    [Fact]
    public void Convert_SymmetricSecret_ReturnsNullWithoutDeserializing()
    {
        var secret = CreatePersistedSecret(
            SecretTypes.Symmetric,
            SecretEncodings.SymmetricRaw,
            256
        );

        var resource = Converter.Convert(secret);

        Assert.Null(resource);
    }

    // See ADR-1268.
    [Fact]
    public void Convert_KeyTypeWithoutJsonWebKeyProjection_ReturnsNullWithoutDeserializing()
    {
        IJsonWebKeyProjection? projection = null;
        var mockProjectionCatalog = MockRepository.Create<IJsonWebKeyProjectionCatalog>();
        mockProjectionCatalog
            .Setup(x => x.TryGet(SecretTypes.Rsa, out projection))
            .Returns(false)
            .Verifiable();
        var converter = new DefaultSecretPublicKeyConverter(
            MockSecretSerializer.Object,
            ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>(),
            mockProjectionCatalog.Object
        );
        var secret = CreatePersistedSecret(
            SecretTypes.Rsa,
            SecretEncodings.Pkcs8,
            2048,
            publicKey: "spki"
        );

        var resource = converter.Convert(secret);

        Assert.Null(resource);
    }

    #endregion
}
