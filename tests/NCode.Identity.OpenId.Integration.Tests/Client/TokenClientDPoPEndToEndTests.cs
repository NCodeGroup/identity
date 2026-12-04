// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NCode.Buffers;
using NCode.Identity.Jose;
using NCode.Identity.Jwt;
using NCode.Identity.OpenId.Client;
using NCode.Identity.OpenId.Integration.Tests.Infrastructure;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.Collections;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using Xunit;

namespace NCode.Identity.OpenId.Integration.Tests.Client;

/// <summary>
/// Proves <see cref="ITokenClient"/> binds tokens with DPoP (RFC 9449) against the NCode OpenID provider hosted
/// in-process: the client pushes <c>dpop_jkt</c> with its authorization request, answers the provider's
/// <c>use_dpop_nonce</c> challenge with a fresh proof, and the issued access token is bound to the proof key.
/// </summary>
public class TokenClientDPoPEndToEndTests
{
    private const string SecretKeyRing = "dpop-e2e-secret";
    private const string KeyRingA = "dpop-e2e-a";
    private const string KeyRingB = "dpop-e2e-b";
    private const string RotatedKeyRing = "dpop-e2e-rotated";
    private const string ClientSecret = "dpop-e2e-Wq4mZ8vK2nT7xR5bL9cY3hF6jD1sGp0E";
    private const string RedirectUri = "https://client.example/callback";
    private const string UserName = "dpop-e2e-user";
    private const string Password = "dpop-e2e-password";
    private const string State = "dpop-e2e-state";
    private const string Nonce = "dpop-e2e-nonce";
    private const string TokenPath = "/oauth2/token";
    private const string ParPath = "/oauth2/par";

    #region Scaffolding

    private static ServiceProvider CreateClientProvider(
        HostApplicationFactory factory,
        ConcurrentQueue<RecordedHttpExchange> exchanges,
        ECDsa keyA,
        ECDsa keyB
    )
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        serviceCollection
            .AddSecretsLibrary()
            .AddJoseLibrary()
            .AddJwtLibrary()
            .AddOpenIdClientLibrary();
        serviceCollection
            .AddHttpClient(OpenIdClientDefaults.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => factory.Server.CreateHandler())
            .AddHttpMessageHandler(() => new RecordingHttpMessageHandler(exchanges));

        AddRing(
            serviceCollection,
            SecretKeyRing,
            keyFactory =>
                [keyFactory.CreateSymmetric(new KeyMetadata { KeyId = "s" }, ClientSecret.AsSpan())]
        );
        AddRing(
            serviceCollection,
            KeyRingA,
            keyFactory => [keyFactory.CreateEcc(new KeyMetadata { KeyId = $"{KeyRingA}-a" }, keyA)]
        );
        AddRing(
            serviceCollection,
            KeyRingB,
            keyFactory => [keyFactory.CreateEcc(new KeyMetadata { KeyId = $"{KeyRingB}-b" }, keyB)]
        );
        AddRing(
            serviceCollection,
            RotatedKeyRing,
            keyFactory =>
                [
                    keyFactory.CreateEcc(new KeyMetadata { KeyId = $"{RotatedKeyRing}-b" }, keyB),
                    keyFactory.CreateEcc(new KeyMetadata { KeyId = $"{RotatedKeyRing}-a" }, keyA),
                ]
        );
        return serviceCollection.BuildServiceProvider();
    }

    private static void AddRing(
        ServiceCollection serviceCollection,
        string name,
        Func<ISecretKeyFactory, SecretKey[]> createKeys
    ) =>
        serviceCollection.AddKeyedSingleton<ISecretKeyCollectionProvider>(
            name,
            (serviceProvider, _) =>
                serviceProvider
                    .GetRequiredService<ISecretKeyCollectionProviderFactory>()
                    .CreateStatic(
                        createKeys(serviceProvider.GetRequiredService<ISecretKeyFactory>())
                    )
        );

    private static ClientRegistration CreateRegistration(string clientId, string dpopKeyRing) =>
        new(
            HostApplicationFactory.TestServerIssuer,
            clientId,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic
        )
        {
            KeyRing = SecretKeyRing,
            DPoPKeyRing = dpopKeyRing,
        };

    private static async ValueTask SeedClientAsync(
        HostApplicationFactory factory,
        string clientId,
        CancellationToken cancellationToken
    )
    {
        await factory.SeedLocalAccountAsync(UserName, Password, cancellationToken);
        await factory.SeedSharedSecretClientWithSettingsAsync(
            clientId,
            ClientSecret,
            OpenIdProtocol.ClientAuthenticationMethods.ClientSecretBasic,
            new Dictionary<string, object> { [OpenIdSettingNames.DPoPNonceRequired] = true },
            [RedirectUri],
            cancellationToken
        );
    }

    // prompt=none lets the signed-in end-user's session answer the request without an interactive page.
    private static async ValueTask<(AuthorizationRequestResult Result, string Code)> AuthorizeAsync(
        HostApplicationFactory factory,
        ServiceProvider provider,
        ClientRegistration registration,
        CancellationToken cancellationToken
    )
    {
        var request = new AuthorizationRequest(RedirectUri, State, TestPkce.CodeVerifier)
        {
            Nonce = Nonce,
            Scope = $"{OpenIdProtocol.ScopeTypes.OpenId} {OpenIdProtocol.ScopeTypes.OfflineAccess}",
            AdditionalParameters = new Dictionary<string, string>
            {
                [OpenIdProtocol.Parameters.Prompt] = OpenIdProtocol.PromptTypes.None,
            },
        };
        var result = await provider
            .GetRequiredService<IAuthorizationRequestClient>()
            .CreateAuthorizationUriAsync(registration, request, cancellationToken);
        Assert.True(result.IsSuccess, result.Error?.ToString());
        Assert.NotNull(result.AuthorizationUri);

        var browser = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false,
            }
        );
        var sessionCookie = await InteractiveLogin.SignInAsync(
            browser,
            UserName,
            Password,
            cancellationToken
        );

        using var authorizeRequest = new HttpRequestMessage(
            HttpMethod.Get,
            result.AuthorizationUri
        );
        authorizeRequest.Headers.Add(
            "Cookie",
            $"{InteractiveLogin.SessionCookieName}={sessionCookie}"
        );
        using var authorizeResponse = await browser.SendAsync(authorizeRequest, cancellationToken);

        var location = authorizeResponse.Headers.Location;
        Assert.NotNull(location);
        Assert.StartsWith(RedirectUri, location.OriginalString, StringComparison.Ordinal);
        var parameters = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal(State, parameters[OpenIdProtocol.Parameters.State]);
        var code = parameters[OpenIdProtocol.Parameters.AuthorizationCode];
        Assert.True(
            !string.IsNullOrEmpty(code),
            $"error='{parameters[OpenIdProtocol.Parameters.ErrorCode]}'"
        );

        return (result, code);
    }

    private static async ValueTask<TokenResult> RedeemAsync(
        ServiceProvider provider,
        ClientRegistration registration,
        string code,
        CancellationToken cancellationToken
    ) =>
        await provider
            .GetRequiredService<ITokenClient>()
            .RequestTokenAsync(
                registration,
                new AuthorizationCodeTokenRequest(code, RedirectUri, TestPkce.CodeVerifier),
                cancellationToken
            );

    // RFC 7638: the SHA-256 of the required members of the public key in lexicographic order.
    private static string ComputeThumbprint(ECDsa key)
    {
        var parameters = key.ExportParameters(false);
        var json =
            $$"""{"crv":"P-256","kty":"EC","x":"{{BinaryTextEncoding.EncodeToString(parameters.Q.X, BinaryTextFormat.Base64UrlStrict)}}","y":"{{BinaryTextEncoding.EncodeToString(parameters.Q.Y, BinaryTextFormat.Base64UrlStrict)}}"}""";
        return BinaryTextEncoding.EncodeToString(
            SHA256.HashData(SecureEncoding.UTF8.GetBytes(json)),
            BinaryTextFormat.Base64UrlStrict
        );
    }

    private static JsonElement DecodePayload(string? jwt)
    {
        Assert.False(string.IsNullOrEmpty(jwt));
        var segments = jwt.Split('.');
        Assert.Equal(3, segments.Length);

        return JsonElement.Parse(
            SecureEncoding.UTF8.GetString(
                BinaryTextEncoding.DecodeToArray(segments[1], BinaryTextFormat.Base64UrlStrict)
            )
        );
    }

    #endregion

    #region RequestTokenAsync Tests

    [Fact]
    public async Task RequestTokenAsync_WhenTheProviderRequiresANonce_RetriesOnceAndBindsTheTokenToTheKey()
    {
        const string clientId = "it-dpop-e2e-nonce";

        using var keyA = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var keyB = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var factory = new HostApplicationFactory();
        await SeedClientAsync(factory, clientId, CancellationToken.None);
        var exchanges = new ConcurrentQueue<RecordedHttpExchange>();
        await using var provider = CreateClientProvider(factory, exchanges, keyA, keyB);
        var registration = CreateRegistration(clientId, KeyRingA);
        var thumbprint = ComputeThumbprint(keyA);

        var metadata = await provider
            .GetRequiredService<IProviderMetadataResolver>()
            .GetMetadataAsync(registration.Authority, CancellationToken.None);
        Assert.Contains("ES256", metadata.DPoPSigningAlgValuesSupported ?? []);

        var (result, code) = await AuthorizeAsync(
            factory,
            provider,
            registration,
            CancellationToken.None
        );
        Assert.Equal(thumbprint, result.DPoPJwkThumbprint);

        var push = Assert.Single(exchanges, exchange => exchange.Path == ParPath);
        var pushBody = HttpUtility.ParseQueryString(push.Body ?? string.Empty);
        Assert.Equal(thumbprint, pushBody[OpenIdProtocol.Parameters.DPoPJwkThumbprint]);
        Assert.Null(push.DPoPProof);

        var tokenResult = await RedeemAsync(provider, registration, code, CancellationToken.None);

        Assert.True(tokenResult.IsSuccess, tokenResult.Error?.ToString());
        Assert.Equal(
            OpenIdProtocol.TokenTypes.DPoP,
            tokenResult.Response.TokenType,
            ignoreCase: true
        );
        Assert.Equal(thumbprint, tokenResult.DPoPJwkThumbprint);

        var tokenExchanges = exchanges.Where(exchange => exchange.Path == TokenPath).ToList();
        Assert.Equal(2, tokenExchanges.Count);
        var challenge = tokenExchanges[0];
        var retry = tokenExchanges[1];

        Assert.Equal(HttpStatusCode.BadRequest, challenge.StatusCode);
        Assert.NotNull(challenge.ResponseBody);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.UseDPoPNonce,
            JsonElement
                .Parse(challenge.ResponseBody)
                .GetProperty(OpenIdProtocol.Parameters.ErrorCode)
                .GetString()
        );
        Assert.False(string.IsNullOrEmpty(challenge.DPoPNonce));
        var challengeProof = DecodePayload(challenge.DPoPProof);
        Assert.False(challengeProof.TryGetProperty("nonce", out _));

        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var retryProof = DecodePayload(retry.DPoPProof);
        Assert.Equal(challenge.DPoPNonce, retryProof.GetProperty("nonce").GetString());
        Assert.NotEqual(
            challengeProof.GetProperty("jti").GetString(),
            retryProof.GetProperty("jti").GetString()
        );

        var accessToken = DecodePayload(tokenResult.Response.AccessToken);
        Assert.Equal(
            thumbprint,
            accessToken
                .GetProperty("cnf")
                .GetProperty(OpenIdProtocol.ConfirmationMethods.JwkThumbprint)
                .GetString()
        );
    }

    [Fact]
    public async Task RequestTokenAsync_WithAProofFromAnotherKey_IsRefusedForACodeBoundByDPoPJkt()
    {
        const string clientId = "it-dpop-e2e-code-binding";

        using var keyA = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var keyB = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var factory = new HostApplicationFactory();
        await SeedClientAsync(factory, clientId, CancellationToken.None);
        var exchanges = new ConcurrentQueue<RecordedHttpExchange>();
        await using var provider = CreateClientProvider(factory, exchanges, keyA, keyB);
        var registrationA = CreateRegistration(clientId, KeyRingA);
        var registrationB = CreateRegistration(clientId, KeyRingB);

        var (result, code) = await AuthorizeAsync(
            factory,
            provider,
            registrationA,
            CancellationToken.None
        );
        Assert.Equal(ComputeThumbprint(keyA), result.DPoPJwkThumbprint);

        var tokenResult = await RedeemAsync(provider, registrationB, code, CancellationToken.None);

        Assert.False(tokenResult.IsSuccess);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidDPoPProof, tokenResult.Error?.Error);

        var tokenExchanges = exchanges.Where(exchange => exchange.Path == TokenPath).ToList();
        Assert.Equal(2, tokenExchanges.Count);
        var challenge = tokenExchanges[0];
        var refusal = tokenExchanges[1];

        Assert.Equal(HttpStatusCode.BadRequest, challenge.StatusCode);
        Assert.NotNull(challenge.ResponseBody);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.UseDPoPNonce,
            JsonElement
                .Parse(challenge.ResponseBody)
                .GetProperty(OpenIdProtocol.Parameters.ErrorCode)
                .GetString()
        );
        Assert.False(string.IsNullOrEmpty(challenge.DPoPNonce));

        Assert.Equal(HttpStatusCode.BadRequest, refusal.StatusCode);
        Assert.NotNull(refusal.ResponseBody);
        Assert.Equal(
            OpenIdProtocol.ErrorCodes.InvalidDPoPProof,
            JsonElement
                .Parse(refusal.ResponseBody)
                .GetProperty(OpenIdProtocol.Parameters.ErrorCode)
                .GetString()
        );
        Assert.Equal(
            challenge.DPoPNonce,
            DecodePayload(refusal.DPoPProof).GetProperty("nonce").GetString()
        );
    }

    [Fact]
    public async Task RequestTokenAsync_RefreshAfterTheKeyRingRotates_KeepsTheKeyTheTokenIsBoundTo()
    {
        const string clientId = "it-dpop-e2e-rotation";

        using var keyA = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var keyB = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var factory = new HostApplicationFactory();
        await SeedClientAsync(factory, clientId, CancellationToken.None);
        var exchanges = new ConcurrentQueue<RecordedHttpExchange>();
        await using var provider = CreateClientProvider(factory, exchanges, keyA, keyB);
        var registrationA = CreateRegistration(clientId, KeyRingA);
        var registrationRotated = CreateRegistration(clientId, RotatedKeyRing);
        var thumbprintA = ComputeThumbprint(keyA);
        var thumbprintB = ComputeThumbprint(keyB);

        var (_, code) = await AuthorizeAsync(
            factory,
            provider,
            registrationA,
            CancellationToken.None
        );
        var redeemed = await RedeemAsync(provider, registrationA, code, CancellationToken.None);

        Assert.True(redeemed.IsSuccess, redeemed.Error?.ToString());
        var refreshToken = redeemed.Response.RefreshToken;
        Assert.False(string.IsNullOrEmpty(refreshToken));
        Assert.Equal(thumbprintA, redeemed.DPoPJwkThumbprint);

        var tokenClient = provider.GetRequiredService<ITokenClient>();

        var refused = await tokenClient.RequestTokenAsync(
            registrationRotated,
            new RefreshTokenRequest(refreshToken) { DPoPJwkThumbprint = thumbprintB },
            CancellationToken.None
        );

        Assert.False(refused.IsSuccess);
        Assert.Equal(OpenIdProtocol.ErrorCodes.InvalidDPoPProof, refused.Error?.Error);

        var refreshed = await tokenClient.RequestTokenAsync(
            registrationRotated,
            new RefreshTokenRequest(refreshToken)
            {
                DPoPJwkThumbprint = redeemed.DPoPJwkThumbprint,
            },
            CancellationToken.None
        );

        Assert.True(refreshed.IsSuccess, refreshed.Error?.ToString());
        Assert.Equal(
            OpenIdProtocol.TokenTypes.DPoP,
            refreshed.Response.TokenType,
            ignoreCase: true
        );
        Assert.Equal(thumbprintA, refreshed.DPoPJwkThumbprint);
        Assert.Equal(
            thumbprintA,
            DecodePayload(refreshed.Response.AccessToken)
                .GetProperty("cnf")
                .GetProperty(OpenIdProtocol.ConfirmationMethods.JwkThumbprint)
                .GetString()
        );

        var challenges = exchanges
            .Where(exchange => exchange.Path == TokenPath && exchange.ResponseBody is not null)
            .Count(exchange =>
                JsonElement
                    .Parse(exchange.ResponseBody!)
                    .TryGetProperty(OpenIdProtocol.Parameters.ErrorCode, out var error)
                && error.GetString() == OpenIdProtocol.ErrorCodes.UseDPoPNonce
            );
        Assert.Equal(1, challenges);
    }

    #endregion
}
