// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Commands;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Handlers;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Messages;
using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Messages;
using NCode.Identity.Settings;
using NCode.Jose;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Endpoints.Authorization.Handlers;

public class DefaultAuthenticateHandlerTests : BaseTests
{
    #region Scaffolding

    private Mock<OpenIdContext> MockContext { get; set; } = null!;
    private Mock<ISessionService> MockSessionService { get; set; } = null!;

    // A request that ends before it reads the subject.
    private DefaultAuthenticateHandler CreateHandler() =>
        new(NullLogger<DefaultAuthenticateHandler>.Instance, MockSessionService.Object);

    // A request that reads the subject; only one that issues a ticket for a subject id normalizes it.
    private DefaultAuthenticateHandler CreateHandler(string? subjectId, bool issuesTicket = true)
    {
        MockContext
            .Setup(x => x.GetSubjectId(It.IsAny<ClaimsPrincipal>()))
            .Returns(subjectId)
            .Verifiable();
        if (subjectId is not null && issuesTicket)
        {
            MockContext
                .Setup(x => x.NormalizeSubjectId(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
                .Returns((ClaimsPrincipal subject, string _) => subject)
                .Verifiable();
        }

        return new DefaultAuthenticateHandler(
            NullLogger<DefaultAuthenticateHandler>.Instance,
            MockSessionService.Object
        );
    }

    private (
        AuthenticateCommand command,
        Mock<IAuthenticationService> authService,
        Mock<IOpenIdError> error
    ) CreateScaffold()
    {
        var mockContext = CreateStrictMock<OpenIdContext>();
        MockContext = mockContext;
        MockSessionService = CreateStrictMock<ISessionService>();
        var mockClient = CreateStrictMock<OpenIdClient>();
        var mockAuthRequest = CreateStrictMock<IAuthorizationRequest>();
        var mockSettings = CreateLooseMock<IReadOnlySettingCollection>();
        var mockErrorFactory = CreateLooseMock<IOpenIdErrorFactory>();
        var mockError = CreateLooseMock<IOpenIdError>();
        var mockAuthService = CreateStrictMock<IAuthenticationService>();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(mockAuthService.Object);
        var httpContext = new DefaultHttpContext
        {
            RequestServices = serviceCollection.BuildServiceProvider(),
        };

        mockContext.SetupGet(x => x.Http).Returns(httpContext).Verifiable();
        mockContext.SetupGet(x => x.ErrorFactory).Returns(mockErrorFactory.Object).Verifiable();
        mockClient.SetupGet(x => x.Settings).Returns(mockSettings.Object).Verifiable();
        mockErrorFactory.Setup(x => x.Create(It.IsAny<string>())).Returns(mockError.Object);

        var command = new AuthenticateCommand(
            mockContext.Object,
            mockClient.Object,
            mockAuthRequest.Object
        );

        return (command, mockAuthService, mockError);
    }

    private static void SetupAuthenticate(
        Mock<IAuthenticationService> mockAuthService,
        AuthenticateResult result
    ) =>
        mockAuthService
            .Setup(x => x.AuthenticateAsync(It.IsAny<HttpContext>(), It.IsAny<string?>()))
            .ReturnsAsync(result)
            .Verifiable();

    private static AuthenticateResult SuccessResult()
    {
        var identity = new ClaimsIdentity("scheme");
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, "scheme"));
    }

    private static AuthenticateResult SuccessResultWithSession(string sessionId)
    {
        var identity = new ClaimsIdentity("scheme");
        identity.AddClaim(new Claim(JoseClaimNames.Payload.Sid, sessionId));
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, "scheme"));
    }

    #endregion

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenAuthenticationNone_ReturnsUndefined()
    {
        var (command, mockAuthService, _) = CreateScaffold();
        SetupAuthenticate(mockAuthService, AuthenticateResult.NoResult());

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsUndefined);
    }

    [Fact]
    public async Task HandleAsync_WhenAuthenticationFailed_ReturnsUndefined()
    {
        // A present-but-invalid session cookie self-heals: it is treated as "no session" so the authorize flow prompts
        // for interactive login, rather than dead-ending the end-user with access_denied.
        var (command, mockAuthService, _) = CreateScaffold();
        SetupAuthenticate(
            mockAuthService,
            AuthenticateResult.Fail(new InvalidOperationException("boom"))
        );

        var result = await CreateHandler().HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsUndefined);
    }

    [Fact]
    public async Task HandleAsync_WhenSubjectIdMissing_ReturnsFailedError()
    {
        var (command, mockAuthService, mockError) = CreateScaffold();
        SetupAuthenticate(mockAuthService, SuccessResult());

        var result = await CreateHandler(subjectId: null)
            .HandleAsync(command, CancellationToken.None);

        Assert.True(result.HasError);
        Assert.Same(mockError.Object, result.Error);
    }

    [Fact]
    public async Task HandleAsync_WhenAuthenticated_ReturnsTicket()
    {
        var (command, mockAuthService, _) = CreateScaffold();
        SetupAuthenticate(mockAuthService, SuccessResult());

        var result = await CreateHandler("subject-id").HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsAuthenticated);
        Assert.Equal("subject-id", result.Ticket.Value.PrincipalId);
    }

    [Fact]
    public async Task HandleAsync_WhenSessionValid_SlidesAndReturnsTicket()
    {
        var (command, mockAuthService, _) = CreateScaffold();
        SetupAuthenticate(mockAuthService, SuccessResultWithSession("session-1"));

        var handler = CreateHandler("subject-id");
        MockSessionService
            .Setup(x =>
                x.ValidateAndTouchAsync(
                    MockContext.Object,
                    "session-1",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(true)
            .Verifiable();

        var result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsAuthenticated);
    }

    [Fact]
    public async Task HandleAsync_WhenSessionInvalid_ReturnsUndefined()
    {
        var (command, mockAuthService, _) = CreateScaffold();
        SetupAuthenticate(mockAuthService, SuccessResultWithSession("session-1"));

        var handler = CreateHandler("subject-id", issuesTicket: false);
        MockSessionService
            .Setup(x =>
                x.ValidateAndTouchAsync(
                    MockContext.Object,
                    "session-1",
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(false)
            .Verifiable();

        var result = await handler.HandleAsync(command, CancellationToken.None);

        Assert.True(result.IsUndefined);
    }

    #endregion
}
