// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Secrets.Persistence.Verifiers;
using NCode.Jose.Secrets.Keys;
using NCode.Jose.Secrets.KeyTypes;
using NCode.Jose.Secrets.RemoteKeys;

namespace NCode.Identity.Secrets.Persistence;

public class DefaultPublicJwksReaderTests : IDisposable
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
            catalog,
            new DefaultSecretImporter(catalog),
            serializer,
            TimeProvider.System
        );
    }

    public void Dispose() => Services.Dispose();

    private static string EcJwk(string kid, bool includePrivate = false)
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = ecdsa.ExportParameters(includePrivate);
        var d = includePrivate ? $",\"d\":\"{Base64Url(parameters.D!)}\"" : string.Empty;
        return $"{{\"kty\":\"EC\",\"crv\":\"P-256\",\"kid\":\"{kid}\",\"use\":\"sig\",\"alg\":\"ES256\","
            + $"\"x\":\"{Base64Url(parameters.Q.X!)}\",\"y\":\"{Base64Url(parameters.Q.Y!)}\"{d}}}";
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
}
