// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Messages;
using NCode.Identity.OpenId.Authentication.Endpoints.Token.AuthorizationCode;
using NCode.Identity.OpenId.Authentication.Endpoints.Token.Commands;
using NCode.Identity.OpenId.Authentication.Endpoints.Token.Grants;
using NCode.Identity.OpenId.Authentication.Endpoints.Token.Messages;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Authentication.Subject;
using NCode.Identity.OpenId.Authentication.Tokens;
using NCode.Identity.OpenId.Authentication.Tokens.Models;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Environments;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Messages;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Time;
using NCode.Jose;
using NCode.Mediator;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Endpoints.Token.AuthorizationCode;

public class DefaultAuthorizationCodeGrantHandlerTests : BaseTests
{
    private const string TenantId = "tenant-1";
    private const string AuthorizationCodeValue = "authorization-code";

    private static DateTimeOffset CreatedWhen { get; } =
        DateTimeOffset.Parse("2025-01-01T00:00:00Z", CultureInfo.InvariantCulture);

    private FakeTimeProvider TimeProvider { get; } = new(CreatedWhen);
    private Mock<IPersistedGrantService> MockPersistedGrantService { get; }
    private Mock<ITokenService> MockTokenService { get; }
    private Mock<ISessionService> MockSessionService { get; }
    private DefaultAuthorizationCodeGrantHandler Handler { get; }

    public DefaultAuthorizationCodeGrantHandlerTests()
    {
        MockPersistedGrantService = CreateStrictMock<IPersistedGrantService>();
        MockTokenService = CreateStrictMock<ITokenService>();
        MockSessionService = CreateStrictMock<ISessionService>();
        Handler = new DefaultAuthorizationCodeGrantHandler(
            TimeProvider,
            MockPersistedGrantService.Object,
            MockTokenService.Object,
            MockSessionService.Object
        );
    }

    #region Scaffolding

    private static SubjectAuthentication CreateSubjectAuthentication() =>
        new("scheme", new AuthenticationProperties(), new ClaimsPrincipal(), "subject-id");

    private static SubjectAuthentication CreateSubjectAuthenticationWithSession(string sessionId)
    {
        var identity = new ClaimsIdentity("test");
        identity.AddClaim(new Claim(JoseClaimNames.Payload.Sid, sessionId));
        return new SubjectAuthentication(
            "scheme",
            new AuthenticationProperties(),
            new ClaimsPrincipal(identity),
            "subject-id"
        );
    }

    private PersistedGrant<AuthorizationGrant> CreateSessionGrant(DateTimeOffset? consumedWhen) =>
        new()
        {
            Status = PersistedGrantStatus.Active,
            TenantId = TenantId,
            ClientId = "client-1",
            SubjectId = "subject-1",
            SessionId = "session-xyz",
            ConsumedWhen = consumedWhen,
            Payload = new AuthorizationGrant(
                CreateStrictMock<IAuthorizationRequest>().Object,
                CreateSubjectAuthenticationWithSession("session-xyz")
            ),
        };

    private void SetupReplayLookup(PersistedGrant<AuthorizationGrant>? consumedGrant)
    {
        MockPersistedGrantService
            .Setup(x =>
                x.GetOrDefaultAsync<AuthorizationGrant>(
                    It.IsAny<OpenIdContext>(),
                    It.IsAny<PersistedGrantId>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(new ValueTask<PersistedGrant<AuthorizationGrant>?>(consumedGrant))
            .Verifiable();
    }

    private static PersistedGrantId CreateGrantId() =>
        new()
        {
            TenantId = TenantId,
            GrantType = OpenIdConstants.PersistedGrantTypes.AuthorizationCode,
            GrantKey = AuthorizationCodeValue,
        };

    private static SecurityToken CreateSecurityToken(string tokenValue) =>
        new()
        {
            TokenType = OpenIdProtocol.TokenTypes.Bearer,
            TokenValue = tokenValue,
            TokenLifetime = new TimePeriod
            {
                StartTime = CreatedWhen,
                EndTime = CreatedWhen.AddHours(1),
            },
        };

    private (
        Mock<OpenIdContext> context,
        Mock<OpenIdClient> client,
        Mock<IMediator> mediator,
        Mock<ITokenRequest> tokenRequest,
        Mock<IOpenIdError> error
    ) CreateScaffold()
    {
        var mockContext = CreateStrictMock<OpenIdContext>();
        var mockClient = CreateStrictMock<OpenIdClient>();
        var mockTenant = CreateStrictMock<OpenIdTenant>();
        var mockMediator = CreateStrictMock<IMediator>();
        var mockTokenRequest = CreateStrictMock<ITokenRequest>();
        var mockErrorFactory = CreateLooseMock<IOpenIdErrorFactory>();
        var mockError = CreateLooseMock<IOpenIdError>();

        // Tenant, ErrorFactory and Mediator are read unconditionally at the top of every path.
        mockContext.SetupGet(x => x.Tenant).Returns(mockTenant.Object).Verifiable();
        mockTenant.SetupGet(x => x.TenantId).Returns(TenantId).Verifiable();
        mockContext.SetupGet(x => x.ErrorFactory).Returns(mockErrorFactory.Object).Verifiable();
        mockContext.SetupGet(x => x.Mediator).Returns(mockMediator.Object).Verifiable();
        mockErrorFactory.Setup(x => x.Create(It.IsAny<string>())).Returns(mockError.Object);

        return (mockContext, mockClient, mockMediator, mockTokenRequest, mockError);
    }

    private void SetupConsume(
        Mock<ITokenRequest> mockTokenRequest,
        PersistedGrant<AuthorizationGrant>? persistedGrant
    )
    {
        mockTokenRequest
            .SetupGet(x => x.AuthorizationCode)
            .Returns(AuthorizationCodeValue)
            .Verifiable();

        MockPersistedGrantService
            .Setup(x => x.CreateGrantId(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(CreateGrantId())
            .Verifiable();

        MockPersistedGrantService
            .Setup(x =>
                x.ConsumeOnceOrDefault<AuthorizationGrant>(
                    It.IsAny<OpenIdContext>(),
                    It.IsAny<PersistedGrantId>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(new ValueTask<PersistedGrant<AuthorizationGrant>?>(persistedGrant))
            .Verifiable();
    }

    #endregion

    #region GrantTypes Property Tests

    [Fact]
    public void GrantTypes_Always_ContainsAuthorizationCode()
    {
        Assert.Contains(OpenIdProtocol.GrantTypes.AuthorizationCode, Handler.GrantTypes);
    }

    #endregion

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenAuthorizationCodeMissing_ReturnsMissingParameterError()
    {
        var (mockContext, mockClient, _, mockTokenRequest, mockError) = CreateScaffold();

        mockTokenRequest.SetupGet(x => x.AuthorizationCode).Returns((string?)null).Verifiable();

        var result = await Handler.HandleAsync(
            mockContext.Object,
            mockClient.Object,
            mockTokenRequest.Object,
            ProofOfPossessionBinding.Unbound,
            CancellationToken.None
        );

        Assert.Same(mockError.Object, result);
    }

    [Fact]
    public async Task HandleAsync_WhenGrantNotFound_ReturnsInvalidGrantError()
    {
        var (mockContext, mockClient, _, mockTokenRequest, mockError) = CreateScaffold();

        SetupConsume(mockTokenRequest, null);
        // An unknown code (the grant row does not exist) revokes nothing.
        SetupReplayLookup(null);

        var result = await Handler.HandleAsync(
            mockContext.Object,
            mockClient.Object,
            mockTokenRequest.Object,
            ProofOfPossessionBinding.Unbound,
            CancellationToken.None
        );

        Assert.Same(mockError.Object, result);
    }

    [Fact]
    public async Task HandleAsync_WhenAuthorizationCodeReplayed_TerminatesItsSessionAndReturnsInvalidGrant()
    {
        // RFC 6749 §4.1.2 / ADR-1112: a second redemption of an already-consumed code terminates the
        // end-user session the code was issued under through the session service.
        var (mockContext, mockClient, _, mockTokenRequest, mockError) = CreateScaffold();

        SetupConsume(mockTokenRequest, null);

        var consumedGrant = CreateSessionGrant(CreatedWhen);
        SetupReplayLookup(consumedGrant);

        MockSessionService
            .Setup(x =>
                x.RevokeAsync(
                    It.IsAny<OpenIdContext>(),
                    "session-xyz",
                    SessionTerminationReasons.AuthorizationCodeReplay,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true)
            .Verifiable();

        var result = await Handler.HandleAsync(
            mockContext.Object,
            mockClient.Object,
            mockTokenRequest.Object,
            ProofOfPossessionBinding.Unbound,
            CancellationToken.None
        );

        Assert.Same(mockError.Object, result);
    }

    [Fact]
    public async Task HandleAsync_WhenTheCodeWasNeverRedeemed_TerminatesNoSession()
    {
        // A code that expired unused or was revoked is not a replay, so it terminates no session.
        var (mockContext, mockClient, _, mockTokenRequest, mockError) = CreateScaffold();

        SetupConsume(mockTokenRequest, null);

        var unusedGrant = CreateSessionGrant(null);
        SetupReplayLookup(unusedGrant);

        var result = await Handler.HandleAsync(
            mockContext.Object,
            mockClient.Object,
            mockTokenRequest.Object,
            ProofOfPossessionBinding.Unbound,
            CancellationToken.None
        );

        Assert.Same(mockError.Object, result);
    }

    [Fact]
    public async Task HandleAsync_WhenDPoPJktDoesNotMatchProof_ReturnsError()
    {
        // RFC 9449 §10: a code bound via dpop_jkt must be redeemed with a proof for that same key.
        var (mockContext, mockClient, mockMediator, mockTokenRequest, mockError) = CreateScaffold();

        var mockAuthRequest = CreateStrictMock<IAuthorizationRequest>();
        mockAuthRequest.SetupGet(x => x.DPoPJwkThumbprint).Returns("jkt-1").Verifiable();

        var authorizationGrant = new AuthorizationGrant(
            mockAuthRequest.Object,
            CreateSubjectAuthentication()
        );
        var persistedGrant = new PersistedGrant<AuthorizationGrant>
        {
            Status = PersistedGrantStatus.Active,
            TenantId = TenantId,
            ClientId = "client-1",
            SubjectId = "subject-1",
            SessionId = null,
            Payload = authorizationGrant,
        };
        SetupConsume(mockTokenRequest, persistedGrant);

        mockMediator
            .Setup(x =>
                x.SendAsync(
                    It.IsAny<ValidateTokenGrantCommand<AuthorizationGrant>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        var result = await Handler.HandleAsync(
            mockContext.Object,
            mockClient.Object,
            mockTokenRequest.Object,
            ProofOfPossessionBinding.Unbound,
            CancellationToken.None
        );

        Assert.Same(mockError.Object, result);
    }

    [Fact]
    public async Task HandleAsync_WhenGrantActive_ReturnsTokenResponseWithAccessToken()
    {
        var (mockContext, mockClient, mockMediator, mockTokenRequest, _) = CreateScaffold();

        var mockAuthRequest = CreateStrictMock<IAuthorizationRequest>();
        mockAuthRequest.SetupGet(x => x.Scopes).Returns(["api"]).Verifiable();
        mockAuthRequest.SetupGet(x => x.Nonce).Returns((string?)null).Verifiable();
        mockAuthRequest.SetupGet(x => x.State).Returns((string?)null).Verifiable();
        mockAuthRequest.SetupGet(x => x.Claims).Returns((IRequestClaims?)null).Verifiable();
        mockAuthRequest.SetupGet(x => x.Resources).Returns([]).Verifiable();
        mockAuthRequest.SetupGet(x => x.DPoPJwkThumbprint).Returns((string?)null).Verifiable();

        var authorizationGrant = new AuthorizationGrant(
            mockAuthRequest.Object,
            CreateSubjectAuthentication()
        );
        var persistedGrant = new PersistedGrant<AuthorizationGrant>
        {
            Status = PersistedGrantStatus.Active,
            TenantId = TenantId,
            ClientId = "client-1",
            SubjectId = "subject-1",
            SessionId = null,
            Payload = authorizationGrant,
        };
        SetupConsume(mockTokenRequest, persistedGrant);

        mockContext
            .SetupGet(x => x.Environment)
            .Returns(CreateStrictMock<OpenIdEnvironment>().Object)
            .Verifiable();

        mockMediator
            .Setup(x =>
                x.SendAsync(
                    It.IsAny<ValidateTokenGrantCommand<AuthorizationGrant>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(ValueTask.CompletedTask)
            .Verifiable();

        mockTokenRequest.SetupGet(x => x.Scopes).Returns((List<string>?)null).Verifiable();
        mockTokenRequest.SetupGet(x => x.Resources).Returns((List<string>?)null).Verifiable();
        mockTokenRequest
            .SetupGet(x => x.GrantType)
            .Returns(OpenIdProtocol.GrantTypes.AuthorizationCode)
            .Verifiable();

        MockTokenService
            .Setup(x =>
                x.CreateAccessTokenAsync(
                    mockContext.Object,
                    mockClient.Object,
                    It.IsAny<CreateSecurityTokenRequest>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(new ValueTask<SecurityToken>(CreateSecurityToken("access-token-value")))
            .Verifiable();

        var result = await Handler.HandleAsync(
            mockContext.Object,
            mockClient.Object,
            mockTokenRequest.Object,
            ProofOfPossessionBinding.Unbound,
            CancellationToken.None
        );

        var response = Assert.IsType<TokenResponse>(result);
        Assert.Equal("access-token-value", response.AccessToken);
        Assert.Equal(OpenIdProtocol.TokenTypes.Bearer, response.TokenType);
        Assert.Equal(TimeSpan.FromHours(1), response.ExpiresIn);
        Assert.Equal(["api"], response.Scopes);
    }

    #endregion
}
