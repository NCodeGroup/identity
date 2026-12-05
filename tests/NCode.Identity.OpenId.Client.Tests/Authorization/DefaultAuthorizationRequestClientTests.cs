// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Web;
using Moq;
using NCode.Identity.OpenId.Client.Authorization;
using NCode.Identity.OpenId.Client.Http;
using NCode.Identity.OpenId.Client.MutualTls;
using NCode.Identity.OpenId.Client.Options;
using NCode.Identity.OpenId.Client.Tests.ProofOfPossession;
using NCode.Identity.OpenId.Client.Tokens;
using NCode.Jose.Secrets.Keys;
using Xunit;

namespace NCode.Identity.OpenId.Client.Tests.Authorization;

public class DefaultAuthorizationRequestClientTests : BaseTests, IAsyncLifetime
{
    private const string Authority = "https://op.example.test";

    // RFC 7636 Appendix B
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private Mock<IProviderMetadataResolver> MockMetadataResolver { get; }

    private Mock<IHttpClientFactory> MockHttpClientFactory { get; }

    private DPoPTestContext DPoPContext { get; } = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await DPoPContext.DisposeAsync();

    public DefaultAuthorizationRequestClientTests()
    {
        MockMetadataResolver = CreateStrictMock<IProviderMetadataResolver>();
        MockHttpClientFactory = CreateStrictMock<IHttpClientFactory>();
    }

    private DefaultAuthorizationRequestClient CreateClient(
        StubHttpMessageHandler handler,
        OpenIdProviderMetadata metadata,
        bool expectPush = false,
        Action<ClientAuthenticationContext>? authenticate = null,
        params SecretKey[] dpopKeys
    )
    {
        MockMetadataResolver
            .Setup(x => x.GetMetadataAsync(Authority, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata)
            .Verifiable();

        var mockAuthenticator = CreateStrictMock<IClientAuthenticator>();
        mockAuthenticator.Setup(x => x.MethodName).Returns("test").Verifiable();

        if (expectPush)
        {
            MockHttpClientFactory
                .Setup(x => x.CreateClient(OpenIdClientDefaults.HttpClientName))
                .Returns(new HttpClient(handler, disposeHandler: false))
                .Verifiable();

            mockAuthenticator.Setup(x => x.UsesMutualTls).Returns(false).Verifiable();
            mockAuthenticator
                .Setup(x =>
                    x.AuthenticateAsync(
                        It.IsAny<ClientAuthenticationContext>(),
                        CancellationToken.None
                    )
                )
                .Callback<ClientAuthenticationContext, CancellationToken>(
                    (c, _) => authenticate?.Invoke(c)
                )
                .Returns(ValueTask.CompletedTask)
                .Verifiable();
        }

        var sender = new ClientRequestSender(
            new ProviderHttpClient(
                MockHttpClientFactory.Object,
                Microsoft.Extensions.Options.Options.Create(new OpenIdClientOptions())
            ),
            [mockAuthenticator.Object],
            new ClientCertificateProvider(
                CreateStrictMock<IClientKeyRingProvider>().Object,
                TimeProvider.System
            )
        );

        return new DefaultAuthorizationRequestClient(
            MockMetadataResolver.Object,
            sender,
            DPoPContext.CreateResolver(dpopKeys)
        );
    }

    private static OpenIdProviderMetadata CreateMetadata(
        string? authorizationEndpoint = "https://op.example.test/authorize",
        string? parEndpoint = null,
        bool requirePar = false,
        List<string>? challengeMethods = null,
        List<string>? dpopAlgorithms = null
    ) =>
        new()
        {
            Issuer = Authority,
            TokenEndpoint = "https://op.example.test/token",
            JwksUri = "https://op.example.test/jwks",
            AuthorizationEndpoint = authorizationEndpoint,
            PushedAuthorizationRequestEndpoint = parEndpoint,
            RequirePushedAuthorizationRequests = requirePar,
            CodeChallengeMethodsSupported = challengeMethods,
            DPoPSigningAlgValuesSupported = dpopAlgorithms,
        };

    private static ClientRegistration CreateRegistration(
        bool requirePar = false,
        string? dpopKeyRing = null,
        bool dpopBound = false
    ) =>
        new(Authority, "client-1", "test")
        {
            RequirePushedAuthorizationRequests = requirePar,
            DPoPKeyRing = dpopKeyRing,
            DPoPBoundAccessTokens = dpopBound,
        };

    private static Uri GetUri(AuthorizationRequestResult result) =>
        Assert.IsType<Uri>(result.AuthorizationUri);

    private static AuthorizationRequest CreateRequest() =>
        new("https://app.example.test/cb", "state-1", Verifier)
        {
            Nonce = "n-1",
            Scope = "openid profile",
            ResponseMode = "query",
            Resources = ["https://api1.example.test", "https://api2.example.test"],
            AdditionalParameters = new Dictionary<string, string> { ["prompt"] = "login" },
        };

    #region CreateAuthorizationUriAsync Tests

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithoutParEndpoint_BuildsFrontChannelUri()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata());

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        Assert.Empty(handler.Requests);
        Assert.False(result.IsPushed);
        Assert.Equal("/authorize", GetUri(result).AbsolutePath);
        var query = HttpUtility.ParseQueryString(GetUri(result).Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("client-1", query["client_id"]);
        Assert.Equal("https://app.example.test/cb", query["redirect_uri"]);
        Assert.Equal("state-1", query["state"]);
        Assert.Equal(Challenge, query["code_challenge"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("n-1", query["nonce"]);
        Assert.Equal("openid profile", query["scope"]);
        Assert.Equal("query", query["response_mode"]);
        Assert.Equal(
            ["https://api1.example.test", "https://api2.example.test"],
            Assert.IsType<string[]>(query.GetValues("resource"))
        );
        Assert.Equal("login", query["prompt"]);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithEndpointQuery_KeepsExistingQuery()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(
            handler,
            CreateMetadata(authorizationEndpoint: "https://op.example.test/authorize?tenant=a")
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        var query = HttpUtility.ParseQueryString(GetUri(result).Query);
        Assert.Equal("a", query["tenant"]);
        Assert.Equal("client-1", query["client_id"]);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithReservedCharacters_PercentEncodesParameters()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata());
        var request = new AuthorizationRequest(
            "https://app.example.test/cb",
            "a b&c=d+e/é",
            Verifier
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            request,
            CancellationToken.None
        );

        Assert.Contains("&state=a%20b%26c%3Dd%2Be%2F%C3%A9&", GetUri(result).Query);
        Assert.Equal("a b&c=d+e/é", HttpUtility.ParseQueryString(GetUri(result).Query)["state"]);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithSubDelimiters_PercentEncodesThem()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata());
        var request = new AuthorizationRequest(
            "https://app.example.test/cb",
            "a!b*c(d)e@f",
            Verifier
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            request,
            CancellationToken.None
        );

        Assert.Contains("&state=a%21b%2Ac%28d%29e%40f&", GetUri(result).Query);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WhenProviderRequiresParWithoutEndpoint_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata(requirePar: true));

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WhenRegistrationRequiresParWithoutEndpoint_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata());

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(requirePar: true),
                CreateRequest(),
                CancellationToken.None
            )
        );

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithoutAuthorizationEndpoint_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata(authorizationEndpoint: null));

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithInsecureAuthorizationEndpoint_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(
            handler,
            CreateMetadata(authorizationEndpoint: "http://op.example.test/authorize")
        );

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WhenProviderLacksS256_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata(challengeMethods: ["plain"]));

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WhenProviderAdvertisesS256_BuildsUri()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata(challengeMethods: ["plain", "S256"]));

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        Assert.Empty(handler.Requests);
        Assert.False(result.IsPushed);
        Assert.Equal("/authorize", GetUri(result).AbsolutePath);
    }

    private const string ParEndpoint = "https://op.example.test/par";

    private const string ParSuccessBody =
        """{"request_uri":"urn:ietf:params:oauth:request_uri:abc","expires_in":60}""";

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParEndpoint_PushesAndReturnsRequestUri()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Created, ParSuccessBody);
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        var recorded = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, recorded.Method);
        Assert.Equal(new Uri(ParEndpoint), recorded.RequestUri);
        var body = HttpUtility.ParseQueryString(recorded.Body ?? "");
        Assert.Equal("code", body["response_type"]);
        Assert.Equal(["client-1"], Assert.IsType<string[]>(body.GetValues("client_id")));
        Assert.Equal("https://app.example.test/cb", body["redirect_uri"]);
        Assert.Equal("state-1", body["state"]);
        Assert.Equal(Challenge, body["code_challenge"]);
        Assert.Equal("S256", body["code_challenge_method"]);
        Assert.Equal("n-1", body["nonce"]);
        Assert.Equal("openid profile", body["scope"]);
        Assert.Equal("query", body["response_mode"]);
        Assert.Equal(
            ["https://api1.example.test", "https://api2.example.test"],
            Assert.IsType<string[]>(body.GetValues("resource"))
        );
        Assert.Equal("login", body["prompt"]);
        Assert.Null(body["request_uri"]);

        Assert.True(result.IsPushed);
        Assert.Equal("urn:ietf:params:oauth:request_uri:abc", result.RequestUri);
        Assert.Equal(60, result.ExpiresIn);
        Assert.Equal("/authorize", GetUri(result).AbsolutePath);
        var query = HttpUtility.ParseQueryString(GetUri(result).Query);
        Assert.Equal(["client_id", "request_uri"], query.AllKeys.Order(StringComparer.Ordinal));
        Assert.Equal("client-1", query["client_id"]);
        Assert.Equal("urn:ietf:params:oauth:request_uri:abc", query["request_uri"]);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParEndpoint_WhenAuthenticatorAddsClientId_SendsItOnce()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Created, ParSuccessBody);
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true,
            authenticate: context =>
                context.Parameters.Add(new KeyValuePair<string, string>("client_id", "client-1"))
        );

        await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        var body = HttpUtility.ParseQueryString(Assert.Single(handler.Requests).Body ?? "");
        Assert.Equal(["client-1"], Assert.IsType<string[]>(body.GetValues("client_id")));
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WhenRegistrationRequiresPar_Pushes()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Created, ParSuccessBody);
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(requirePar: true),
            CreateRequest(),
            CancellationToken.None
        );

        Assert.Single(handler.Requests);
        Assert.True(result.IsPushed);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParError_ReturnsError()
    {
        var handler = StubHttpMessageHandler.Respond(
            HttpStatusCode.BadRequest,
            """{"error":"invalid_request"}"""
        );
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        Assert.False(result.IsSuccess);
        Assert.Null(result.AuthorizationUri);
        var error = Assert.IsType<ProtocolError>(result.Error);
        Assert.Equal("invalid_request", error.Error);
        Assert.Equal(400, error.StatusCode);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParOkInsteadOfCreated_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, ParSuccessBody);
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParMissingRequestUri_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(
            HttpStatusCode.Created,
            """{"expires_in":60}"""
        );
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParNonPositiveExpiresIn_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(
            HttpStatusCode.Created,
            """{"request_uri":"urn:ietf:params:oauth:request_uri:abc","expires_in":0}"""
        );
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParExpiresInZeroFraction_ReturnsWholeSeconds()
    {
        var handler = StubHttpMessageHandler.Respond(
            HttpStatusCode.Created,
            """{"request_uri":"urn:ietf:params:oauth:request_uri:abc","expires_in":60.0}"""
        );
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(),
            CreateRequest(),
            CancellationToken.None
        );

        Assert.True(result.IsPushed);
        Assert.Equal("urn:ietf:params:oauth:request_uri:abc", result.RequestUri);
        Assert.Equal(60, result.ExpiresIn);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParExpiresInNonZeroFraction_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(
            HttpStatusCode.Created,
            """{"request_uri":"urn:ietf:params:oauth:request_uri:abc","expires_in":60.5}"""
        );
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithParServerErrorWithoutOAuthError_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(
            HttpStatusCode.InternalServerError,
            "boom",
            "text/plain"
        );
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint),
            expectPush: true
        );

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(),
                CreateRequest(),
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithDPoP_SendsDPoPJkt()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(
            handler,
            CreateMetadata(dpopAlgorithms: ["ES256"]),
            dpopKeys: DPoPContext.EcKey
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(dpopKeyRing: DPoPTestContext.KeyRingName),
            CreateRequest(),
            CancellationToken.None
        );

        var thumbprint = DPoPContext.Thumbprint(DPoPContext.EcKey);
        Assert.Empty(handler.Requests);
        Assert.Equal(thumbprint, HttpUtility.ParseQueryString(GetUri(result).Query)["dpop_jkt"]);
        Assert.Equal(thumbprint, result.DPoPJwkThumbprint);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithDPoPAndPar_PushesDPoPJkt()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.Created, ParSuccessBody);
        var client = CreateClient(
            handler,
            CreateMetadata(parEndpoint: ParEndpoint, dpopAlgorithms: ["ES256"]),
            expectPush: true,
            dpopKeys: DPoPContext.EcKey
        );

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(dpopKeyRing: DPoPTestContext.KeyRingName),
            CreateRequest(),
            CancellationToken.None
        );

        var thumbprint = DPoPContext.Thumbprint(DPoPContext.EcKey);
        var body = HttpUtility.ParseQueryString(Assert.Single(handler.Requests).Body ?? "");
        Assert.Equal([thumbprint], Assert.IsType<string[]>(body.GetValues("dpop_jkt")));
        var query = HttpUtility.ParseQueryString(GetUri(result).Query);
        Assert.Equal(["client_id", "request_uri"], query.AllKeys.Order(StringComparer.Ordinal));
        Assert.Equal(thumbprint, result.DPoPJwkThumbprint);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WithoutDPoPSupport_SendsNoDPoPJkt()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata(), dpopKeys: DPoPContext.EcKey);

        var result = await client.CreateAuthorizationUriAsync(
            CreateRegistration(dpopKeyRing: DPoPTestContext.KeyRingName),
            CreateRequest(),
            CancellationToken.None
        );

        Assert.Null(HttpUtility.ParseQueryString(GetUri(result).Query)["dpop_jkt"]);
        Assert.Null(result.DPoPJwkThumbprint);
    }

    [Fact]
    public async Task CreateAuthorizationUriAsync_WhenDPoPBoundWithoutSupport_Throws()
    {
        var handler = StubHttpMessageHandler.Respond(HttpStatusCode.OK, "");
        var client = CreateClient(handler, CreateMetadata(), dpopKeys: DPoPContext.EcKey);

        await Assert.ThrowsAsync<OpenIdProviderException>(async () =>
            await client.CreateAuthorizationUriAsync(
                CreateRegistration(dpopKeyRing: DPoPTestContext.KeyRingName, dpopBound: true),
                CreateRequest(),
                CancellationToken.None
            )
        );

        Assert.Empty(handler.Requests);
    }

    #endregion
}
