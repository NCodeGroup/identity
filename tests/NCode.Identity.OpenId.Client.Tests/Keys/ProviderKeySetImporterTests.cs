// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.OpenId.Client.Keys;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.KeyTypes;
using NCode.Jwk;
using Xunit;

namespace NCode.Identity.OpenId.Client.Tests.Keys;

public class ProviderKeySetImporterTests : BaseTests, IAsyncLifetime
{
    private ServiceProvider ServiceProvider { get; } = CreateServiceProvider();

    private static ServiceProvider CreateServiceProvider()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection.AddSecretsLibrary();
        return serviceCollection.BuildServiceProvider();
    }

    private ProviderKeySetImporter CreateImporter() =>
        new(ServiceProvider.GetRequiredService<ISecretKeyTypeCatalog>());

    private static JsonElement Parse(string json) => JsonElement.Parse(json);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await ServiceProvider.DisposeAsync();

    #region TryImport Tests

    [Fact]
    public void TryImport_WithTwoRsaKeys_ImportsBothWithKeyIds()
    {
        using var rsa1 = RSA.Create(2048);
        using var rsa2 = RSA.Create(2048);
        var json = TestJwks.Set(TestJwks.Rsa(rsa1, "k1"), TestJwks.Rsa(rsa2, "k2"));

        var result = CreateImporter().TryImport(Parse(json), out var keys, out var error);

        Assert.True(result);
        Assert.Null(error);
        Assert.NotNull(keys);
        Assert.Equal(["k1", "k2"], keys.Select(key => key.KeyId));
    }

    [Fact]
    public void TryImport_WithEncryptionKey_SkipsItAndImportsTheOther()
    {
        using var rsa1 = RSA.Create(2048);
        using var rsa2 = RSA.Create(2048);
        var json = TestJwks.Set(TestJwks.Rsa(rsa1, "enc", "enc"), TestJwks.Rsa(rsa2, "sig1"));

        var result = CreateImporter().TryImport(Parse(json), out var keys, out _);

        Assert.True(result);
        Assert.NotNull(keys);
        Assert.Equal("sig1", Assert.Single(keys).KeyId);
    }

    [Fact]
    public void TryImport_WithPrivateMember_RefusesTheSet()
    {
        using var rsa1 = RSA.Create(2048);
        using var rsa2 = RSA.Create(2048);
        var privateKey = TestJwks.Rsa(rsa1, "k1");
        privateKey["d"] = BinaryTextEncoding.EncodeToString(
            rsa1.ExportParameters(true).D!,
            BinaryTextFormat.Base64UrlStrict
        );
        var json = TestJwks.Set(TestJwks.Rsa(rsa2, "k2"), privateKey);

        var result = CreateImporter().TryImport(Parse(json), out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryImport_WithContributedTypesPrivateMember_RefusesTheSet()
    {
        var keyType = new JsonWebKeyTypeDescriptor("XKP", ["pub"], ["sk"]);
        var mockDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockDescriptor.Setup(x => x.JwkKeyType).Returns(keyType).Verifiable();
        ISecretKeyTypeDescriptor? descriptor = mockDescriptor.Object;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGetByJwkKeyType("XKP", out descriptor))
            .Returns(true)
            .Verifiable();
        var importer = new ProviderKeySetImporter(mockCatalog.Object);
        var keySet = Parse("""{"keys":[{"kty":"XKP","pub":"AAAA","sk":"AAAA"}]}""");

        var result = importer.TryImport(keySet, out _, out var error);

        Assert.False(result);
        Assert.Contains("private", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryImport_WithUnregisteredKeyTypeCarryingARegisteredTypesPrivateMember_RefusesTheSet()
    {
        var keyType = new JsonWebKeyTypeDescriptor("XKP", ["pub"], ["sk"]);
        var mockDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockDescriptor.Setup(x => x.JwkKeyType).Returns(keyType).Verifiable();
        ISecretKeyTypeDescriptor[] descriptors = [mockDescriptor.Object];
        ISecretKeyTypeDescriptor? unregistered = null;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGetByJwkKeyType("XYZ", out unregistered))
            .Returns(false)
            .Verifiable();
        mockCatalog.Setup(x => x.Descriptors).Returns(descriptors).Verifiable();
        var importer = new ProviderKeySetImporter(mockCatalog.Object);
        var keySet = Parse("""{"keys":[{"kty":"XYZ","sk":"AAAA"}]}""");

        var result = importer.TryImport(keySet, out _, out var error);

        Assert.False(result);
        Assert.Contains("private", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryImport_WithoutKeyTypeCarryingARegisteredTypesPrivateMember_RefusesTheSet()
    {
        var keyType = new JsonWebKeyTypeDescriptor("XKP", ["pub"], ["sk"]);
        var mockDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockDescriptor.Setup(x => x.JwkKeyType).Returns(keyType).Verifiable();
        ISecretKeyTypeDescriptor[] descriptors = [mockDescriptor.Object];
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog.Setup(x => x.Descriptors).Returns(descriptors).Verifiable();
        var importer = new ProviderKeySetImporter(mockCatalog.Object);
        var keySet = Parse("""{"keys":[{"sk":"AAAA"}]}""");

        var result = importer.TryImport(keySet, out _, out var error);

        Assert.False(result);
        Assert.Contains("private", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryImport_WithSymmetricKey_RefusesTheSet()
    {
        using var rsa = RSA.Create(2048);
        var json = TestJwks.Set(
            TestJwks.Rsa(rsa, "k1"),
            new Dictionary<string, object>
            {
                ["kty"] = "oct",
                ["k"] = "AAAA",
                ["kid"] = "s",
            }
        );

        var result = CreateImporter().TryImport(Parse(json), out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryImport_WithDuplicateKeyId_RefusesTheSet()
    {
        using var rsa1 = RSA.Create(2048);
        using var rsa2 = RSA.Create(2048);
        var json = TestJwks.Set(TestJwks.Rsa(rsa1, "dup"), TestJwks.Rsa(rsa2, "dup"));

        var result = CreateImporter().TryImport(Parse(json), out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryImport_WithUnknownKeyType_SkipsIt()
    {
        using var rsa = RSA.Create(2048);
        var json = TestJwks.Set(
            new Dictionary<string, object> { ["kty"] = "XYZ" },
            TestJwks.Rsa(rsa, "k1")
        );

        var result = CreateImporter().TryImport(Parse(json), out var keys, out _);

        Assert.True(result);
        Assert.NotNull(keys);
        Assert.Equal("k1", Assert.Single(keys).KeyId);
    }

    [Fact]
    public void TryImport_WithOnlyAKeyTypeWithoutJsonWebKeyForm_ReturnsError()
    {
        var mockDescriptor = CreateStrictMock<ISecretKeyTypeDescriptor>();
        mockDescriptor
            .Setup(x => x.JwkKeyType)
            .Returns((JsonWebKeyTypeDescriptor?)null)
            .Verifiable();
        ISecretKeyTypeDescriptor[] descriptors = [mockDescriptor.Object];
        ISecretKeyTypeDescriptor? descriptor = mockDescriptor.Object;
        var mockCatalog = CreateStrictMock<ISecretKeyTypeCatalog>();
        mockCatalog
            .Setup(x => x.TryGetByJwkKeyType("XKP", out descriptor))
            .Returns(true)
            .Verifiable();
        mockCatalog.Setup(x => x.Descriptors).Returns(descriptors).Verifiable();
        var importer = new ProviderKeySetImporter(mockCatalog.Object);
        var keySet = Parse("""{"keys":[{"kty":"XKP","kid":"x-1","pub":"AAAA"}]}""");

        var result = importer.TryImport(keySet, out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.Contains("no usable", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryImport_WithNonObjectElement_SkipsIt()
    {
        using var rsa = RSA.Create(2048);
        var json = TestJwks.Set(TestJwks.Rsa(rsa, "k1")).Replace("\"keys\":[", "\"keys\":[1,");

        var result = CreateImporter().TryImport(Parse(json), out var keys, out _);

        Assert.True(result);
        Assert.NotNull(keys);
        Assert.Equal("k1", Assert.Single(keys).KeyId);
    }

    [Fact]
    public void TryImport_WithKeyWithoutKeyType_SkipsIt()
    {
        using var rsa = RSA.Create(2048);
        var json = TestJwks.Set(
            new Dictionary<string, object> { ["kid"] = "nokty" },
            TestJwks.Rsa(rsa, "k1")
        );

        var result = CreateImporter().TryImport(Parse(json), out var keys, out _);

        Assert.True(result);
        Assert.NotNull(keys);
        Assert.Equal("k1", Assert.Single(keys).KeyId);
    }

    [Fact]
    public void TryImport_WithKeyOperationsWithoutVerify_SkipsIt()
    {
        using var rsa1 = RSA.Create(2048);
        using var rsa2 = RSA.Create(2048);
        var signOnly = TestJwks.Rsa(rsa1, "signonly");
        signOnly["key_ops"] = new[] { "sign" };
        var json = TestJwks.Set(signOnly, TestJwks.Rsa(rsa2, "k1"));

        var result = CreateImporter().TryImport(Parse(json), out var keys, out _);

        Assert.True(result);
        Assert.NotNull(keys);
        Assert.Equal("k1", Assert.Single(keys).KeyId);
    }

    [Fact]
    public void TryImport_WithMalformedKeyMaterial_SkipsIt()
    {
        using var rsa = RSA.Create(2048);
        var json = TestJwks.Set(
            new Dictionary<string, object>
            {
                ["kty"] = "RSA",
                ["kid"] = "bad",
                ["n"] = "!!!",
                ["e"] = "AQAB",
            },
            TestJwks.Rsa(rsa, "k1")
        );

        var result = CreateImporter().TryImport(Parse(json), out var keys, out _);

        Assert.True(result);
        Assert.NotNull(keys);
        Assert.Equal("k1", Assert.Single(keys).KeyId);
    }

    [Theory]
    [InlineData("""{"keys":[]}""")]
    [InlineData("[]")]
    public void TryImport_WithNoKeys_RefusesTheSet(string json)
    {
        var result = CreateImporter().TryImport(Parse(json), out var keys, out var error);

        Assert.False(result);
        Assert.Null(keys);
        Assert.NotNull(error);
    }

    #endregion
}
