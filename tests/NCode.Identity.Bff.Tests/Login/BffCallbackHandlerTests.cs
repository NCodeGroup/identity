// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Identity.Bff.Auditing;
using NCode.Identity.Bff.Cookies;
using NCode.Identity.Bff.Login;
using NCode.Identity.Bff.Sessions;
using NCode.Identity.Bff.Tests.Diagnostics;
using NCode.Identity.Bff.Tests.Frontends;
using NCode.Identity.OpenId;
using NCode.Identity.OpenId.Client;
using NCode.Jose;
using Xunit;

namespace NCode.Identity.Bff.Tests.Login;

public class BffCallbackHandlerTests : BaseTests
{
    private const string Issuer = "https://op.example.com";
    private const string State = "state-value";
    private const string Nonce = "nonce-value";

    // 32 random bytes in unpadded base64url.
    private static string LoginSecret { get; } = new('a', 43);

    private Mock<BffLoginTransactionService> TransactionService { get; }
    private Mock<IProviderMetadataResolver> MetadataResolver { get; }
    private Mock<IBffAuditRecorder> AuditRecorder { get; }
    private Mock<ITokenClient> TokenClient { get; }
    private Mock<IIdTokenValidator> IdTokenValidator { get; }
    private Mock<IUserInfoClient> UserInfoClient { get; }
    private bool LoadUserInfo { get; set; }
    private Mock<IBffSessionManager> SessionManager { get; }
    private FakeTimeProvider TimeProvider { get; } =
        new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private List<IBffLoginGate> Gates { get; } = [];
    private List<IBffSessionClaimContributor> ClaimContributors { get; } = [];

    public BffCallbackHandlerTests()
    {
        TransactionService = CreateStrictMock<BffLoginTransactionService>(
            BffTestTelemetry.Instrument(CreateStrictMock<IBffSessionStore>().Object)
        );
        MetadataResolver = CreateStrictMock<IProviderMetadataResolver>();
        AuditRecorder = CreateStrictMock<IBffAuditRecorder>();
        TokenClient = CreateStrictMock<ITokenClient>();
        IdTokenValidator = CreateStrictMock<IIdTokenValidator>();
        UserInfoClient = CreateStrictMock<IUserInfoClient>();
        SessionManager = CreateStrictMock<IBffSessionManager>();
    }

    private BffCallbackHandler CreateHandler()
    {
        var frontends = BffTestFrontends.CreateCatalog(options =>
            options.UserInfo.Load = LoadUserInfo
        );
        var timeProvider = TimeProvider;
        return new BffCallbackHandler(
            frontends,
            TransactionService.Object,
            new BffCookies(timeProvider),
            MetadataResolver.Object,
            TokenClient.Object,
            IdTokenValidator.Object,
            UserInfoClient.Object,
            Gates,
            ClaimContributors,
            SessionManager.Object,
            AuditRecorder.Object,
            timeProvider,
            CreateLooseMock<ILogger<BffCallbackHandler>>().Object
        );
    }

    private static DefaultHttpContext CreateHttpContext(string query, string? oldHandle = null)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("app.example.com");
        httpContext.Request.QueryString = new QueryString(query);
        var cookie = $"{BffTestFrontends.LoginCookieName}={LoginSecret}";
        if (oldHandle is not null)
            cookie += $"; {BffTestFrontends.SessionCookieName}={oldHandle}";
        httpContext.Request.Headers.Cookie = cookie;
        httpContext.Response.Body = new MemoryStream();
        return httpContext;
    }

    private void SetupTake(string? state, BffLoginTransactionResult result) =>
        TransactionService
            .Setup(x => x.TakeAsync(state, LoginSecret, It.IsAny<CancellationToken>()))
            .ReturnsAsync(result)
            .Verifiable();

    private void SetupTransaction(bool issSupported)
    {
        var transaction = new BffLoginTransaction
        {
            Frontend = BffTestFrontends.Name,
            Issuer = Issuer,
            RedirectUri = "https://app.example.com/bff/callback",
            CodeVerifier = "verifier",
            Nonce = Nonce,
            ReturnUrl = "/home",
        };
        SetupTake(State, new BffLoginTransactionResult(transaction, null));
        var metadata = new OpenIdProviderMetadata
        {
            Issuer = Issuer,
            AuthorizationResponseIssParameterSupported = issSupported,
        };
        MetadataResolver
            .Setup(x => x.GetMetadataAsync(Issuer, It.IsAny<CancellationToken>()))
            .ReturnsAsync(metadata)
            .Verifiable();
    }

    private void SetupAudit(string reason) =>
        AuditRecorder
            .Setup(x =>
                x.LoginFailedAsync(It.IsAny<HttpContext>(), reason, It.IsAny<CancellationToken>())
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

    private async ValueTask AssertFailsAsync(
        DefaultHttpContext httpContext,
        string reason,
        CancellationToken cancellationToken
    )
    {
        await CreateHandler().HandleAsync(httpContext, cancellationToken);

        Assert.Equal(StatusCodes.Status302Found, httpContext.Response.StatusCode);
        Assert.Equal($"/?error={reason}", httpContext.Response.Headers.Location.ToString());
    }

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_NoState_FailsWithUnknownState()
    {
        SetupTake(null, new BffLoginTransactionResult(null, BffLoginFailureReasons.UnknownState));
        SetupAudit(BffLoginFailureReasons.UnknownState);

        await AssertFailsAsync(
            CreateHttpContext("?code=abc"),
            BffLoginFailureReasons.UnknownState,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_NoTransaction_FailsWithUnknownState()
    {
        SetupTake(State, new BffLoginTransactionResult(null, BffLoginFailureReasons.UnknownState));
        SetupAudit(BffLoginFailureReasons.UnknownState);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.UnknownState,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_InitiatorMismatch_FailsWithInitiatorMismatch()
    {
        SetupTake(
            State,
            new BffLoginTransactionResult(null, BffLoginFailureReasons.InitiatorMismatch)
        );
        SetupAudit(BffLoginFailureReasons.InitiatorMismatch);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.InitiatorMismatch,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_TransactionOfAnotherFrontend_FailsWithFrontendMismatch()
    {
        var transaction = new BffLoginTransaction { Frontend = "other", Issuer = Issuer };
        SetupTake(State, new BffLoginTransactionResult(transaction, null));
        SetupAudit(BffLoginFailureReasons.FrontendMismatch);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.FrontendMismatch,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_ErrorResponse_FailsWithAuthorizationError()
    {
        SetupTake(
            State,
            new BffLoginTransactionResult(
                new BffLoginTransaction { Frontend = BffTestFrontends.Name },
                null
            )
        );
        SetupAudit(BffLoginFailureReasons.AuthorizationError);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&error=access_denied"),
            BffLoginFailureReasons.AuthorizationError,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_IssuerMismatch_FailsWithIssuerMismatch()
    {
        SetupTransaction(issSupported: true);
        SetupAudit(BffLoginFailureReasons.IssuerMismatch);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc&iss=https%3A%2F%2Fevil.example.com"),
            BffLoginFailureReasons.IssuerMismatch,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_MissingIssWhenSupported_FailsWithIssuerMismatch()
    {
        SetupTransaction(issSupported: true);
        SetupAudit(BffLoginFailureReasons.IssuerMismatch);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.IssuerMismatch,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_NoCode_FailsWithInvalidResponse()
    {
        SetupTransaction(issSupported: false);
        SetupAudit(BffLoginFailureReasons.InvalidResponse);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}"),
            BffLoginFailureReasons.InvalidResponse,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_TokenErrorResult_FailsWithTokenError()
    {
        SetupTransaction(issSupported: false);
        SetupToken(new TokenResult(new ProtocolError(OpenIdProtocol.ErrorCodes.InvalidGrant, 400)));
        SetupAudit(BffLoginFailureReasons.TokenError);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.TokenError,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_ProviderException_FailsWithProviderUnavailable()
    {
        SetupTransaction(issSupported: false);
        TokenClient
            .Setup(x =>
                x.RequestTokenAsync(
                    It.IsAny<ClientRegistration>(),
                    It.IsAny<TokenRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Throws(new OpenIdProviderException("unavailable"))
            .Verifiable();
        SetupAudit(BffLoginFailureReasons.ProviderUnavailable);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.ProviderUnavailable,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_TokenTransportFailure_FailsWithProviderUnavailable()
    {
        SetupTransaction(issSupported: false);
        TokenClient
            .Setup(x =>
                x.RequestTokenAsync(
                    It.IsAny<ClientRegistration>(),
                    It.IsAny<TokenRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Throws(new HttpRequestException("down"))
            .Verifiable();
        SetupAudit(BffLoginFailureReasons.ProviderUnavailable);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.ProviderUnavailable,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_MetadataUnavailable_FailsWithProviderUnavailable()
    {
        var transaction = new BffLoginTransaction
        {
            Frontend = BffTestFrontends.Name,
            Issuer = Issuer,
        };
        SetupTake(State, new BffLoginTransactionResult(transaction, null));
        MetadataResolver
            .Setup(x => x.GetMetadataAsync(Issuer, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OpenIdProviderException("unavailable"))
            .Verifiable();
        SetupAudit(BffLoginFailureReasons.ProviderUnavailable);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.ProviderUnavailable,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_IdTokenKeysUnavailable_FailsWithProviderUnavailable()
    {
        SetupTransaction(issSupported: false);
        SetupSuccessfulToken();
        IdTokenValidator
            .Setup(x =>
                x.ValidateAsync(
                    It.IsAny<ClientRegistration>(),
                    It.IsAny<IdTokenValidationRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new OpenIdProviderException("jwks unavailable"))
            .Verifiable();
        SetupAudit(BffLoginFailureReasons.ProviderUnavailable);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.ProviderUnavailable,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_NoIdToken_FailsWithTokenError()
    {
        SetupTransaction(issSupported: false);
        SetupToken(new TokenResult(new TokenResponse { AccessToken = "at" }));
        SetupAudit(BffLoginFailureReasons.TokenError);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.TokenError,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_NonceMismatch_FailsWithNonceMismatch()
    {
        SetupTransaction(issSupported: false);
        SetupSuccessfulToken();
        SetupValidation(
            new IdTokenValidationResult(
                TokenValidationFailureCodes.NonceMismatch,
                "The nonce is wrong."
            )
        );
        SetupAudit(BffLoginFailureReasons.NonceMismatch);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.NonceMismatch,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_InvalidIdToken_FailsWithIdTokenInvalid()
    {
        SetupTransaction(issSupported: false);
        SetupSuccessfulToken();
        SetupValidation(
            new IdTokenValidationResult(
                TokenValidationFailureCodes.InvalidSignature,
                "The signature is wrong."
            )
        );
        SetupAudit(BffLoginFailureReasons.IdTokenInvalid);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.IdTokenInvalid,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_GateRejects_FailsWithRejectedByGate()
    {
        SetupTransaction(issSupported: false);
        SetupSuccessfulToken();
        var identity = new ClaimsIdentity([new Claim(JoseClaimNames.Payload.Sub, "user-1")]);
        SetupValidation(new IdTokenValidationResult(default(JsonElement)) { Identity = identity });
        var gate = CreateStrictMock<IBffLoginGate>();
        gate.Setup(x =>
                x.AllowAsync(It.IsAny<BffLoginGateContext>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(false)
            .Verifiable();
        Gates.Add(gate.Object);
        SetupAudit(BffLoginFailureReasons.RejectedByGate);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.RejectedByGate,
            CancellationToken.None
        );
    }

    private BffSessionMetadata? CreatedMetadata { get; set; }
    private BffSessionPayload? CreatedPayload { get; set; }

    private void SetupSuccess(TokenResponse response)
    {
        SetupTransaction(issSupported: false);
        SetupToken(new TokenResult(response) { DPoPJwkThumbprint = "jkt" });
        var identity = new ClaimsIdentity([
            new Claim(JoseClaimNames.Payload.Sub, "user-1"),
            new Claim(JoseClaimNames.Payload.Sid, "sid-1"),
        ]);
        SetupValidation(new IdTokenValidationResult(default(JsonElement)) { Identity = identity });
        SessionManager
            .Setup(x =>
                x.CreateAsync(
                    It.IsAny<BffSessionMetadata>(),
                    It.IsAny<BffSessionPayload>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<BffSessionMetadata, BffSessionPayload, CancellationToken>(
                (metadata, payload, _) =>
                {
                    CreatedMetadata = metadata;
                    CreatedPayload = payload;
                }
            )
            .ReturnsAsync(
                new BffSessionState(
                    new string('h', 43),
                    "key",
                    1,
                    new BffSessionMetadata(),
                    new BffSessionPayload()
                )
            )
            .Verifiable();
        AuditRecorder
            .Setup(x =>
                x.LoginSucceededAsync(
                    It.IsAny<HttpContext>(),
                    "user-1",
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
    }

    [Fact]
    public async Task HandleAsync_Success_CreatesSessionSetsCookieAndRedirects()
    {
        var response = new TokenResponse
        {
            AccessToken = "at",
            IdToken = "idt",
            RefreshToken = "rt",
            ExpiresIn = 300,
        };
        SetupSuccess(response);
        var httpContext = CreateHttpContext($"?state={State}&code=abc");

        await CreateHandler().HandleAsync(httpContext, CancellationToken.None);

        var now = TimeProvider.GetUtcNow();
        var metadata = Assert.IsType<BffSessionMetadata>(CreatedMetadata);
        Assert.Equal(BffTestFrontends.Name, metadata.Frontend);
        Assert.Equal(Issuer, metadata.Issuer);
        Assert.Equal("user-1", metadata.Subject);
        Assert.Equal("sid-1", metadata.SessionId);
        Assert.Equal(now, metadata.CreatedAt);
        var sessionOptions = BffTestFrontends.CreateOptions().Session;
        Assert.Equal(now + sessionOptions.AbsoluteLifetime, metadata.AbsoluteExpiresAt);
        Assert.Equal(now + sessionOptions.IdleTimeout, metadata.IdleExpiresAt);
        var payload = Assert.IsType<BffSessionPayload>(CreatedPayload);
        Assert.Equal("idt", payload.IdToken);
        Assert.Equal("rt", payload.RefreshToken);
        Assert.Equal("jkt", payload.DPoPJwkThumbprint);
        Assert.NotEmpty(payload.LogoutGuard);
        var token = Assert.Single(payload.AccessTokens);
        Assert.Equal("at", token.Value);
        Assert.Equal(OpenIdProtocol.TokenTypes.Bearer, token.TokenType);
        Assert.Equal(now + TimeSpan.FromSeconds(300), token.ExpiresAt);
        Assert.Equal(StatusCodes.Status302Found, httpContext.Response.StatusCode);
        Assert.Equal("/home", httpContext.Response.Headers.Location.ToString());
        Assert.Contains(
            BffTestFrontends.SessionCookieName,
            httpContext.Response.Headers.SetCookie.ToString()
        );
    }

    [Fact]
    public async Task HandleAsync_Success_RecordsTheFrontendsAuthorityAndClientId()
    {
        SetupSuccess(new TokenResponse { AccessToken = "at", IdToken = "idt" });

        await CreateHandler()
            .HandleAsync(CreateHttpContext($"?state={State}&code=abc"), CancellationToken.None);

        var metadata = Assert.IsType<BffSessionMetadata>(CreatedMetadata);
        Assert.Equal(BffTestFrontends.Authority, metadata.Authority);
        Assert.Equal(BffTestFrontends.ClientId, metadata.ClientId);
    }

    [Fact]
    public async Task HandleAsync_RefreshTokenExpiresIn_CapsAbsoluteExpiry()
    {
        var response = new TokenResponse
        {
            AccessToken = "at",
            IdToken = "idt",
            ExtensionData = new Dictionary<string, JsonElement>
            {
                ["refresh_token_expires_in"] = JsonSerializer.SerializeToElement(600),
            },
        };
        SetupSuccess(response);

        await CreateHandler()
            .HandleAsync(CreateHttpContext($"?state={State}&code=abc"), CancellationToken.None);

        var metadata = Assert.IsType<BffSessionMetadata>(CreatedMetadata);
        var expected = TimeProvider.GetUtcNow() + TimeSpan.FromSeconds(600);
        Assert.Equal(expected, metadata.AbsoluteExpiresAt);
        Assert.Equal(expected, metadata.IdleExpiresAt);
    }

    [Fact]
    public async Task HandleAsync_OldSession_EndsItAsReplaced()
    {
        SetupSuccess(new TokenResponse { AccessToken = "at", IdToken = "idt" });
        var oldHandle = new string('o', 43);
        var oldMetadata = new BffSessionMetadata { Subject = "old" };
        SessionManager
            .Setup(x => x.LoadAsync(oldHandle, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new BffSessionState(oldHandle, "old-key", 1, oldMetadata, new BffSessionPayload())
            )
            .Verifiable();
        SessionManager
            .Setup(x =>
                x.EndAsync(
                    It.IsAny<HttpContext?>(),
                    "old-key",
                    oldMetadata,
                    BffSessionEndReasons.Replaced,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true)
            .Verifiable();

        await CreateHandler()
            .HandleAsync(
                CreateHttpContext($"?state={State}&code=abc", oldHandle),
                CancellationToken.None
            );
    }

    #endregion

    #region StoreClaims Tests

    [Fact]
    public void StoreClaims_WithNonceAndEmail_DropsNonceAndKeepsEmail()
    {
        var identity = new ClaimsIdentity([
            new Claim(JoseClaimNames.Payload.Nonce, Nonce),
            new Claim(JoseClaimNames.Payload.Email, "user@example.com"),
        ]);

        var result = BffSessionPrincipal.StoreClaims(
            BffSessionPrincipal.SelectSessionClaims(identity)
        );

        var stored = Assert.Single(result);
        Assert.Equal(JoseClaimNames.Payload.Email, stored.Type);
        Assert.Equal("user@example.com", stored.Value);
    }

    [Fact]
    public void MergeUserInfo_WithAClaimTypeOfTheIdToken_ReplacesItsClaims()
    {
        var idTokenClaims = new[]
        {
            new Claim(JoseClaimNames.Payload.Sub, "user-1"),
            new Claim(JoseClaimNames.Payload.Email, "old@example.com"),
            new Claim(JoseClaimNames.Payload.Name, "Ada"),
        };
        var userInfo = new ClaimsIdentity([
            new Claim(JoseClaimNames.Payload.Email, "new@example.com"),
            new Claim(JoseClaimNames.Payload.Nonce, "replayed"),
            new Claim("groups", "a"),
            new Claim("groups", "b"),
        ]);

        var merged = BffSessionPrincipal.MergeUserInfo(idTokenClaims, userInfo);

        Assert.Equal(
            [
                (JoseClaimNames.Payload.Sub, "user-1"),
                (JoseClaimNames.Payload.Name, "Ada"),
                (JoseClaimNames.Payload.Email, "new@example.com"),
                ("groups", "a"),
                ("groups", "b"),
            ],
            merged.Select(claim => (claim.Type, claim.Value))
        );
    }

    #endregion

    #region UserInfo Tests

    private void SetupUserInfo(Func<UserInfoResult> answer) =>
        UserInfoClient
            .Setup(x =>
                x.GetUserInfoAsync(
                    It.IsAny<ClientRegistration>(),
                    It.Is<UserInfoRequest>(request =>
                        request.AccessToken == "at"
                        && request.ExpectedSubject == "user-1"
                        && request.DPoPJwkThumbprint == "jkt"
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(() => ValueTask.FromResult(answer()))
            .Verifiable();

    private void SetupUserInfoFailedLogin()
    {
        SetupTransaction(issSupported: false);
        SetupToken(
            new TokenResult(new TokenResponse { AccessToken = "at", IdToken = "idt" })
            {
                DPoPJwkThumbprint = "jkt",
            }
        );
        var identity = new ClaimsIdentity([new Claim(JoseClaimNames.Payload.Sub, "user-1")]);
        SetupValidation(new IdTokenValidationResult(default(JsonElement)) { Identity = identity });
    }

    [Fact]
    public async Task HandleAsync_WithUserInfoLoad_AddsTheUserInfoClaimsButNeverTheAnchors()
    {
        LoadUserInfo = true;
        SetupSuccess(new TokenResponse { AccessToken = "at", IdToken = "idt" });
        SetupUserInfo(() =>
            new UserInfoResult(
                default,
                new ClaimsIdentity([
                    new Claim(JoseClaimNames.Payload.Sub, "user-1"),
                    new Claim(JoseClaimNames.Payload.Sid, "forged-sid"),
                    new Claim(JoseClaimNames.Payload.Acr, "forged-acr"),
                    new Claim(JoseClaimNames.Payload.Email, "ada@example.com"),
                ])
            )
        );

        await CreateHandler()
            .HandleAsync(CreateHttpContext($"?state={State}&code=abc"), CancellationToken.None);

        var payload = Assert.IsType<BffSessionPayload>(CreatedPayload);
        Assert.Equal(
            [
                (JoseClaimNames.Payload.Sub, "user-1"),
                (JoseClaimNames.Payload.Sid, "sid-1"),
                (JoseClaimNames.Payload.Email, "ada@example.com"),
            ],
            payload.Claims.Select(claim => (claim.Type, claim.Value))
        );
    }

    [Fact]
    public async Task HandleAsync_WithUserInfoLoad_WhenUserInfoFails_FailsWithUserInfoFailed()
    {
        LoadUserInfo = true;
        SetupUserInfoFailedLogin();
        SetupUserInfo(() =>
            new UserInfoResult(
                UserInfoFailureCodes.SubjectMismatch,
                "The UserInfo response is about another subject than the ID token."
            )
        );
        SetupAudit(BffLoginFailureReasons.UserInfoFailed);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.UserInfoFailed,
            CancellationToken.None
        );
    }

    [Fact]
    public async Task HandleAsync_WithUserInfoLoad_WhenTheProviderIsUnavailable_FailsWithProviderUnavailable()
    {
        LoadUserInfo = true;
        SetupUserInfoFailedLogin();
        SetupUserInfo(() => throw new OpenIdProviderException("The UserInfo endpoint is down."));
        SetupAudit(BffLoginFailureReasons.ProviderUnavailable);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.ProviderUnavailable,
            CancellationToken.None
        );
    }

    #endregion
    #region Session Claim Contributor Tests

    [Fact]
    public async Task HandleAsync_WithClaimContributors_StoresTheShapedClaimsInOrder()
    {
        SetupSuccess(new TokenResponse { AccessToken = "at", IdToken = "idt" });
        var first = CreateStrictMock<IBffSessionClaimContributor>();
        first
            .Setup(x =>
                x.ContributeAsync(It.IsAny<BffSessionClaimContext>(), It.IsAny<CancellationToken>())
            )
            .Callback<BffSessionClaimContext, CancellationToken>(
                (context, _) =>
                {
                    Assert.Equal(Issuer, context.Issuer);
                    Assert.Equal("user-1", context.Subject);
                    context.AddClaim(new Claim("role", "admin"));
                    context.AddClaim(new Claim("role", "auditor"));
                }
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        var second = CreateStrictMock<IBffSessionClaimContributor>();
        second
            .Setup(x =>
                x.ContributeAsync(It.IsAny<BffSessionClaimContext>(), It.IsAny<CancellationToken>())
            )
            .Callback<BffSessionClaimContext, CancellationToken>(
                (context, _) =>
                {
                    // The second contributor sees the first one's claims.
                    Assert.Equal(2, context.RemoveClaims("role"));
                    context.AddClaim(new Claim("role", "user"));
                }
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        ClaimContributors.Add(first.Object);
        ClaimContributors.Add(second.Object);

        await CreateHandler()
            .HandleAsync(CreateHttpContext($"?state={State}&code=abc"), CancellationToken.None);

        var payload = Assert.IsType<BffSessionPayload>(CreatedPayload);
        Assert.Equal(
            [JoseClaimNames.Payload.Sub, JoseClaimNames.Payload.Sid, "role"],
            payload.Claims.Select(claim => claim.Type)
        );
        Assert.Equal("user", payload.Claims[2].Value);
    }

    [Fact]
    public async Task HandleAsync_WithClaimContributors_LetsTheGatesJudgeTheShapedClaims()
    {
        SetupTransaction(issSupported: false);
        SetupSuccessfulToken();
        var identity = new ClaimsIdentity([new Claim(JoseClaimNames.Payload.Sub, "user-1")]);
        SetupValidation(new IdTokenValidationResult(default(JsonElement)) { Identity = identity });
        var contributor = CreateStrictMock<IBffSessionClaimContributor>();
        contributor
            .Setup(x =>
                x.ContributeAsync(It.IsAny<BffSessionClaimContext>(), It.IsAny<CancellationToken>())
            )
            .Callback<BffSessionClaimContext, CancellationToken>(
                (context, _) => context.AddClaim(new Claim("account_status", "disabled"))
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();
        ClaimContributors.Add(contributor.Object);
        var gate = CreateStrictMock<IBffLoginGate>();
        gate.Setup(x =>
                x.AllowAsync(
                    It.Is<BffLoginGateContext>(context =>
                        context.Principal.HasClaim("account_status", "disabled")
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false)
            .Verifiable();
        Gates.Add(gate.Object);
        SetupAudit(BffLoginFailureReasons.RejectedByGate);

        await AssertFailsAsync(
            CreateHttpContext($"?state={State}&code=abc"),
            BffLoginFailureReasons.RejectedByGate,
            CancellationToken.None
        );
    }

    #endregion

    private void SetupToken(TokenResult result) =>
        TokenClient
            .Setup(x =>
                x.RequestTokenAsync(
                    It.IsAny<ClientRegistration>(),
                    It.IsAny<TokenRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    private void SetupSuccessfulToken() =>
        SetupToken(new TokenResult(new TokenResponse { AccessToken = "at", IdToken = "idt" }));

    private void SetupValidation(IdTokenValidationResult result) =>
        IdTokenValidator
            .Setup(x =>
                x.ValidateAsync(
                    It.IsAny<ClientRegistration>(),
                    It.Is<IdTokenValidationRequest>(r => r.Nonce == Nonce && r.State == State),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();
}
