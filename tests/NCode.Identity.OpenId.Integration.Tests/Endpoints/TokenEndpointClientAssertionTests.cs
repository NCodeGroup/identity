// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using NCode.Buffers;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Endpoints;

/// <summary>
/// Verifies JWT-bearer client authentication at the token endpoint (OpenID Connect Core §9, RFC 7523). The
/// <c>client_secret_jwt</c> branch is exercised end-to-end here because its symmetric key is the seeded client secret;
/// the <c>private_key_jwt</c> branch shares the same validation pipeline, differing only in the signing-key family.
/// </summary>
public class TokenEndpointClientAssertionTests
{
    private const string ClientId = "it-assert-client";
    private const string ClientSecret = "confidential-secret-value-0123456789";
    private const string TokenPath = "/oauth2/token";

    private static HttpClient CreateClient(HostApplicationFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async ValueTask<string> GetIssuerAsync(
        HttpClient client,
        CancellationToken cancellationToken
    ) => await GetMetadataAsync(client, "issuer", cancellationToken);

    private static async ValueTask<string> GetMetadataAsync(
        HttpClient client,
        string name,
        CancellationToken cancellationToken
    )
    {
        using var response = await client.GetAsync(
            "/.well-known/openid-configuration",
            cancellationToken
        );
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var jsonElement = JsonElement.Parse(body);
        return jsonElement.GetProperty(name).GetString()
            ?? throw new InvalidOperationException($"The discovery document has no '{name}'.");
    }

    private static string BuildClientSecretJwt(
        string clientId,
        string clientSecret,
        string audience,
        string? jti = null,
        DateTimeOffset? expires = null,
        DateTimeOffset? issuedAt = null
    )
    {
        var now = DateTimeOffset.UtcNow;
        var header = new Dictionary<string, object> { ["alg"] = "HS256", ["typ"] = "JWT" };
        var payload = new Dictionary<string, object>
        {
            ["iss"] = clientId,
            ["sub"] = clientId,
            ["aud"] = audience,
            ["jti"] = jti ?? Guid.NewGuid().ToString("N"),
            ["iat"] = (issuedAt ?? now).ToUnixTimeSeconds(),
            ["exp"] = (expires ?? now.AddMinutes(5)).ToUnixTimeSeconds(),
        };

        var encodedHeader = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(header),
            BinaryTextFormat.Base64UrlStrict
        );
        var encodedPayload = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(payload),
            BinaryTextFormat.Base64UrlStrict
        );
        var signingInput = $"{encodedHeader}.{encodedPayload}";

        using var hmac = new HMACSHA256(SecureEncoding.UTF8.GetBytes(clientSecret));
        var signature = hmac.ComputeHash(SecureEncoding.ASCII.GetBytes(signingInput));

        return $"{signingInput}.{BinaryTextEncoding.EncodeToString(signature, BinaryTextFormat.Base64UrlStrict)}";
    }

    private static string BuildPrivateKeyJwt(
        string clientId,
        RSA privateKey,
        string audience,
        string? jti = null
    )
    {
        var now = DateTimeOffset.UtcNow;
        var header = new Dictionary<string, object> { ["alg"] = "RS256", ["typ"] = "JWT" };
        var payload = new Dictionary<string, object>
        {
            ["iss"] = clientId,
            ["sub"] = clientId,
            ["aud"] = audience,
            ["jti"] = jti ?? Guid.NewGuid().ToString("N"),
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(5).ToUnixTimeSeconds(),
        };

        var encodedHeader = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(header),
            BinaryTextFormat.Base64UrlStrict
        );
        var encodedPayload = BinaryTextEncoding.EncodeToString(
            JsonSerializer.SerializeToUtf8Bytes(payload),
            BinaryTextFormat.Base64UrlStrict
        );
        var signingInput = $"{encodedHeader}.{encodedPayload}";

        var signature = privateKey.SignData(
            SecureEncoding.ASCII.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );

        return $"{signingInput}.{BinaryTextEncoding.EncodeToString(signature, BinaryTextFormat.Base64UrlStrict)}";
    }

    private static FormUrlEncodedContent ClientAssertionBody(string assertion) =>
        new(
            new Dictionary<string, string>
            {
                ["grant_type"] = OpenIdProtocol.GrantTypes.ClientCredentials,
                ["scope"] = TestPlatformSettingsProvider.ApiScope,
                ["client_assertion_type"] = OpenIdProtocol.ClientAssertionTypes.JwtBearer,
                ["client_assertion"] = assertion,
            }
        );

    private static async ValueTask AssertInvalidClientAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken
    )
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var jsonElement = JsonElement.Parse(body);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.InvalidClient,
            jsonElement.GetProperty("error").GetString()
        );
    }

    private static async ValueTask<HostApplicationFactory> CreateSeededFactoryAsync(
        CancellationToken cancellationToken
    )
    {
        var factory = new HostApplicationFactory();
        await factory.SeedClientSecretJwtClientAsync(
            ClientId,
            ClientSecret,
            [OpenIdProtocol.GrantTypes.ClientCredentials],
            cancellationToken
        );
        await factory.SeedResourceServerWithClientGrantAsync(
            ClientId,
            "it-assert-rs-api",
            "https://api.assert.integration.test",
            [TestPlatformSettingsProvider.ApiScope],
            cancellationToken
        );
        return factory;
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_ReturnsAccessToken()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var assertion = BuildClientSecretJwt(ClientId, ClientSecret, issuer);

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);

        var jsonElement = JsonElement.Parse(body);
        Assert.False(string.IsNullOrEmpty(jsonElement.GetProperty("access_token").GetString()));
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenExpAtMaxNumericDate_Returns400()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var assertion = BuildClientSecretJwt(
            ClientId,
            ClientSecret,
            issuer,
            expires: DateTimeOffset.MaxValue
        );

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        await AssertInvalidClientAsync(response, CancellationToken.None);
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenLifetimeExceedsMaximum_Returns400()
    {
        // The default client_assertion_max_lifetime is five minutes.
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        var assertion = BuildClientSecretJwt(
            ClientId,
            ClientSecret,
            issuer,
            expires: now.AddMinutes(6),
            issuedAt: now
        );

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        await AssertInvalidClientAsync(response, CancellationToken.None);
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenIssuedLongerAgoThanMaximum_Returns400()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        var assertion = BuildClientSecretJwt(
            ClientId,
            ClientSecret,
            issuer,
            expires: now.AddMinutes(1),
            issuedAt: now.AddMinutes(-10)
        );

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        await AssertInvalidClientAsync(response, CancellationToken.None);
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_AdvertisedInDiscovery()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        using var response = await client.GetAsync("/.well-known/openid-configuration");
        var body = await response.Content.ReadAsStringAsync();
        var jsonElement = JsonElement.Parse(body);

        var methods = jsonElement
            .GetProperty("token_endpoint_auth_methods_supported")
            .EnumerateArray()
            .Select(element => element.GetString())
            .ToList();

        Assert.Contains(OpenIdProtocol.ClientAuthenticationMethods.ClientSecretJwt, methods);
        Assert.Contains(OpenIdProtocol.ClientAuthenticationMethods.PrivateKeyJwt, methods);
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenReplayed_Returns400()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var assertion = BuildClientSecretJwt(ClientId, ClientSecret, issuer);

        using var first = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using var second = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);

        var secondBody = await second.Content.ReadAsStringAsync();
        var jsonElement = JsonElement.Parse(secondBody);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.InvalidClient,
            jsonElement.GetProperty("error").GetString()
        );
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenWrongAudience_Returns400()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var assertion = BuildClientSecretJwt(ClientId, ClientSecret, "https://wrong.audience.test");

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        var jsonElement = JsonElement.Parse(body);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.InvalidClient,
            jsonElement.GetProperty("error").GetString()
        );
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenAudienceIsThePublishedTokenEndpoint_ReturnsAccessToken()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var tokenEndpoint = await GetMetadataAsync(
            client,
            "token_endpoint",
            CancellationToken.None
        );
        var assertion = BuildClientSecretJwt(ClientId, ClientSecret, tokenEndpoint);

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenAudienceIsTheTokenEndpointUnderTheRequestsForgedHost_Returns400()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        // The Host header names an origin the tenant does not publish, so an audience built from it is not accepted.
        const string forgedHost = "attacker.test";
        var assertion = BuildClientSecretJwt(
            ClientId,
            ClientSecret,
            $"http://{forgedHost}{TokenPath}"
        );
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenPath);
        request.Headers.Host = forgedHost;
        request.Content = ClientAssertionBody(assertion);

        using var response = await client.SendAsync(request);

        await AssertInvalidClientAsync(response, CancellationToken.None);
    }

    [Fact]
    public async Task PostToken_ClientSecretJwt_WhenTampered_Returns400()
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var assertion = BuildClientSecretJwt(ClientId, "the-wrong-signing-secret", issuer);

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        var jsonElement = JsonElement.Parse(body);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.InvalidClient,
            jsonElement.GetProperty("error").GetString()
        );
    }

    [Theory]
    [InlineData("not-a-jwt")]
    [InlineData("e30.e30.c2ln.e30")]
    [InlineData("!!!.e30.c2ln")]
    [InlineData("WzFd.e30.c2ln")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.WzFd.c2ln")]
    public async Task PostToken_ClientAssertion_WhenMalformed_ReturnsInvalidClient(string assertion)
    {
        using var factory = await CreateSeededFactoryAsync(CancellationToken.None);
        var client = CreateClient(factory);

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        await AssertInvalidClientAsync(response, CancellationToken.None);
    }

    [Fact]
    public async Task PostToken_PrivateKeyJwt_WithRegisteredCertificate_ReturnsAccessToken()
    {
        const string privateKeyClientId = "it-assert-pk-client";

        using var factory = new HostApplicationFactory();
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={privateKeyClientId}",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1
        );
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(1)
        );

        await factory.SeedConfidentialClientWithCertificateAsync(
            privateKeyClientId,
            certificate,
            [OpenIdProtocol.GrantTypes.ClientCredentials],
            CancellationToken.None
        );
        await factory.SeedResourceServerWithClientGrantAsync(
            privateKeyClientId,
            "it-assert-pk-rs-api",
            "https://api.assert-pk.integration.test",
            [TestPlatformSettingsProvider.ApiScope],
            CancellationToken.None
        );

        var client = CreateClient(factory);
        var issuer = await GetIssuerAsync(client, CancellationToken.None);
        var assertion = BuildPrivateKeyJwt(privateKeyClientId, rsa, issuer);

        using var response = await client.PostAsync(TokenPath, ClientAssertionBody(assertion));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);

        var jsonElement = JsonElement.Parse(body);
        Assert.False(string.IsNullOrEmpty(jsonElement.GetProperty("access_token").GetString()));
    }
}
