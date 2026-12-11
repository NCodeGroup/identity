// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NCode.Buffers;
using NCode.Identity.Secrets.Persistence.Verifiers;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;
using NCode.Secrets.Keys;
using NCode.Secrets.KeyTypes;
using NCode.Secrets.RemoteKeys;

namespace NCode.Identity.Secrets.Persistence;

public class DefaultPublicJwksReaderTests : BaseTests
{
    private ServiceProvider Services { get; }
    private DefaultPublicJwksReader Reader { get; }

    public DefaultPublicJwksReaderTests()
    {
        Services = KeyModelServices.Create();
        var catalog = Services.GetRequiredService<ISecretKeyTypeCatalog>();
        var remoteKeyResolver = Services.GetRequiredService<IRemoteKeyResolver>();
        var serializer = new DefaultSecretSerializer(
            catalog,
            TestSecretVerifierSchemes.CreateCatalog(),
            remoteKeyResolver
        );

        Reader = new DefaultPublicJwksReader(
            Services.GetRequiredService<IJsonWebKeyProjectionCatalog>(),
            new DefaultSecretImporter(catalog),
            serializer,
            TimeProvider.System
        );
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Services.Dispose();

        base.Dispose(disposing);
    }

    private DefaultPublicJwksReader CreateReader(IJsonWebKeyProjectionCatalog catalog)
    {
        var mockImporter = CreateStrictMock<ISecretImporter>();
        var mockSerializer = CreateStrictMock<ISecretSerializer>();
        return new DefaultPublicJwksReader(
            catalog,
            mockImporter.Object,
            mockSerializer.Object,
            TimeProvider.System
        );
    }

    private static string EcJwk(string kid)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdsa.ExportParameters(false);
        return $"{{\"kty\":\"EC\",\"crv\":\"P-256\",\"kid\":\"{kid}\",\"use\":\"sig\",\"alg\":\"ES256\","
            + $"\"x\":\"{Base64Url(parameters.Q.X!)}\",\"y\":\"{Base64Url(parameters.Q.Y!)}\"}}";
    }

    private static string RsaJwk(string kid)
    {
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(false);
        return $"{{\"kty\":\"RSA\",\"kid\":\"{kid}\",\"use\":\"sig\",\"alg\":\"RS256\","
            + $"\"n\":\"{Base64Url(parameters.Modulus!)}\",\"e\":\"{Base64Url(parameters.Exponent!)}\"}}";
    }

    private static string Base64Url(byte[] value) =>
        BinaryTextEncoding.EncodeToString(value, BinaryTextFormat.Base64UrlStrict);

    private static JsonElement Set(params string[] keys) =>
        JsonElement.Parse($"{{\"keys\":[{string.Join(",", keys)}]}}");

    public static TheoryData<string> PrivateMembers =>
        ["d", "p", "q", "dp", "dq", "qi", "oth", "k", "priv"];

    private static string With(string jwk, string member, string value) =>
        $"{jwk[..^1]},\"{member}\":\"{value}\"}}";

    #region TryRead Tests

    [Fact]
    public void TryRead_WhenEcAndRsaKeys_ReturnsKeysInOrder()
    {
        var result = Reader.TryRead(
            Set(EcJwk("ec-1"), RsaJwk("rsa-1")),
            out var keys,
            out var error
        );

        Assert.True(result, error);
        Assert.NotNull(keys);
        Assert.Collection(
            keys,
            key => Assert.Equal("ec-1", key.KeyId),
            key => Assert.Equal("rsa-1", key.KeyId)
        );
        Assert.IsAssignableFrom<EccSecretKey>(keys[0]);
        Assert.IsAssignableFrom<RsaSecretKey>(keys[1]);
    }

    [Theory]
    [MemberData(nameof(PrivateMembers))]
    public void TryRead_WhenAKeyCarriesAStandardPrivateMember_RefusesTheSetAsPrivateMaterial(
        string privateMember
    )
    {
        var rsaJwk = RsaJwk("rsa-1");
        var ecJwk = EcJwk("ec-1");
        var withPrivate = With(ecJwk, privateMember, "AAAA");
        var jwks = Set(rsaJwk, withPrivate);

        var result = Reader.TryRead(jwks, out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("private or symmetric", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"kid":"x-1"}""")]
    [InlineData("""{"kty":1,"kid":"x-1"}""")]
    [InlineData("""{"kty":"","kid":"x-1"}""")]
    public void TryRead_WhenAKeyHasNoKeyType_RefusesTheSetForItsKty(string json)
    {
        var ecJwk = EcJwk("ec-1");
        var jwks = Set(ecJwk, json);

        var result = Reader.TryRead(jwks, out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("'kty'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_WhenAKeyTypeIsNotRegistered_RefusesTheSetAsUnsupported()
    {
        var ecJwk = EcJwk("ec-1");
        var unregistered = """{"kty":"XYZ","kid":"x-1","pub":"AAAA"}""";
        var jwks = Set(ecJwk, unregistered);

        var result = Reader.TryRead(jwks, out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("'XYZ' is not supported", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_WhenAContributedKeyCarriesItsPrivateMember_RefusesTheSetAsPrivateMaterial()
    {
        var keyType = new JsonWebKeyTypeDescriptor("XKP", ["pub"], ["sk"]);
        var mockProjection = CreateStrictMock<IJsonWebKeyProjection>();
        mockProjection.Setup(x => x.JwkKeyType).Returns(keyType).Verifiable();
        IJsonWebKeyProjection? projection = mockProjection.Object;
        var mockCatalog = CreateStrictMock<IJsonWebKeyProjectionCatalog>();
        mockCatalog
            .Setup(x => x.TryGetByJwkKeyType("XKP", out projection))
            .Returns(true)
            .Verifiable();
        var reader = CreateReader(mockCatalog.Object);
        var jwks = JsonElement.Parse(
            """{"keys":[{"kty":"XKP","kid":"x-1","pub":"AAAA","sk":"AAAA"}]}"""
        );
        var keyElement = jwks.GetProperty("keys")[0];
        var standardRulesFindPrivate = JsonWebKey.ContainsPrivateKeyMaterial(
            keyElement,
            keyTypeDescriptor: null
        );

        var result = reader.TryRead(jwks, out var keys, out var error);

        Assert.False(standardRulesFindPrivate);
        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("private or symmetric", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_WhenAnUnregisteredKeyCarriesARegisteredTypesPrivateMember_RefusesTheSetAsPrivateMaterial()
    {
        var keyType = new JsonWebKeyTypeDescriptor("XKP", ["pub"], ["sk"]);
        var mockProjection = CreateStrictMock<IJsonWebKeyProjection>();
        mockProjection.Setup(x => x.JwkKeyType).Returns(keyType).Verifiable();
        IJsonWebKeyProjection[] projections = [mockProjection.Object];
        IJsonWebKeyProjection? unregistered = null;
        var mockCatalog = CreateStrictMock<IJsonWebKeyProjectionCatalog>();
        mockCatalog
            .Setup(x => x.TryGetByJwkKeyType("XYZ", out unregistered))
            .Returns(false)
            .Verifiable();
        mockCatalog.Setup(x => x.Projections).Returns(projections).Verifiable();
        var reader = CreateReader(mockCatalog.Object);
        var jwks = JsonElement.Parse("""{"keys":[{"kty":"XYZ","kid":"x-1","sk":"AAAA"}]}""");

        var result = reader.TryRead(jwks, out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("private or symmetric", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_WhenAKeyMemberIsNotBase64Url_RefusesTheSetAsInvalid()
    {
        var malformed = """{"kty":"RSA","kid":"rsa-1","n":"not base64url!","e":"AQAB"}""";

        var result = Reader.TryRead(Set(malformed), out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.StartsWith("The key 'rsa-1' is invalid: ", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(FormatException))]
    [InlineData(typeof(JsonException))]
    public void TryRead_WhenTheProjectionCannotReadTheKey_RefusesTheSetAsInvalid(Type exceptionType)
    {
        var exception = (Exception)
            Activator.CreateInstance(exceptionType, "The key is malformed.")!;
        var keyType = new JsonWebKeyTypeDescriptor("XKP", ["pub"], ["sk"]);
        var mockProjection = CreateStrictMock<IJsonWebKeyProjection>();
        mockProjection.Setup(x => x.JwkKeyType).Returns(keyType).Verifiable();
        mockProjection
            .Setup(x => x.ReadPublicKey(It.IsAny<JsonElement>()))
            .Throws(exception)
            .Verifiable();
        IJsonWebKeyProjection? projection = mockProjection.Object;
        var mockCatalog = CreateStrictMock<IJsonWebKeyProjectionCatalog>();
        mockCatalog
            .Setup(x => x.TryGetByJwkKeyType("XKP", out projection))
            .Returns(true)
            .Verifiable();
        var reader = CreateReader(mockCatalog.Object);
        var jwks = JsonElement.Parse("""{"keys":[{"kty":"XKP","kid":"x-1","pub":"AAAA"}]}""");

        var result = reader.TryRead(jwks, out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.Equal("The key 'x-1' is invalid: The key is malformed.", error);
    }

    [Fact]
    public void TryRead_WhenKidIsDuplicated_ReturnsFalse()
    {
        var result = Reader.TryRead(
            Set(EcJwk("same"), RsaJwk("same")),
            out var keys,
            out var error
        );

        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("not unique", error);
    }

    [Fact]
    public void TryRead_WhenKeyHasNoKid_ReturnsFalse()
    {
        var withoutKid = EcJwk("x")
            .Replace("\"kid\":\"x\",", string.Empty, StringComparison.Ordinal);

        var result = Reader.TryRead(Set(withoutKid), out _, out var error);

        Assert.False(result);
        Assert.Contains("'kid'", error);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"keys\":[]}")]
    [InlineData("{\"keys\":{}}")]
    [InlineData("[]")]
    public void TryRead_WhenSetHasNoKeys_ReturnsFalse(string json)
    {
        var result = Reader.TryRead(JsonElement.Parse(json), out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.NotNull(error);
    }

    #endregion
}
