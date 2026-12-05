// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Moq;
using NCode.Identity.Cryptography;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Subject;
using NCode.Identity.OpenId.Authentication.Tokens.Commands;
using NCode.Identity.OpenId.Authentication.Tokens.Handlers;
using NCode.Identity.OpenId.Authentication.Tokens.Models;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Tenants;
using NCode.Jose;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Tokens.Handlers;

public class DefaultGetAccessTokenPayloadClaimsHandlerTests : BaseTests
{
    private const string TenantId = "tenant-1";
    private const string ClientId = "client-1";

    private static DateTimeOffset CreatedWhen { get; } =
        DateTimeOffset.Parse("2025-01-01T00:00:00Z", CultureInfo.InvariantCulture);

    private Mock<ICryptoService> MockCryptoService { get; }
    private DefaultGetAccessTokenPayloadClaimsHandler Handler { get; }

    public DefaultGetAccessTokenPayloadClaimsHandlerTests()
    {
        MockCryptoService = CreateStrictMock<ICryptoService>();
        Handler = new DefaultGetAccessTokenPayloadClaimsHandler(MockCryptoService.Object);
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

    private (
        GetAccessTokenPayloadClaimsCommand command,
        Dictionary<string, object> payloadClaims
    ) CreateCommand(
        SubjectAuthentication? subjectAuthentication,
        IReadOnlyList<string> scopes,
        TokenConfirmation confirmation = default
    )
    {
        var mockContext = CreateStrictMock<OpenIdContext>();
        var mockClient = CreateStrictMock<OpenIdClient>();
        var mockTenant = CreateStrictMock<OpenIdTenant>();

        mockContext.SetupGet(x => x.Tenant).Returns(mockTenant.Object).Verifiable();
        mockTenant.SetupGet(x => x.TenantId).Returns(TenantId).Verifiable();
        mockClient.SetupGet(x => x.ClientId).Returns(ClientId).Verifiable();

        var tokenRequest = new CreateSecurityTokenRequest
        {
            CreatedWhen = CreatedWhen,
            GrantType = OpenIdProtocol.GrantTypes.AuthorizationCode,
            OriginalScopes = scopes,
            EffectiveScopes = scopes,
            SubjectAuthentication = subjectAuthentication,
            Confirmation = confirmation,
        };

        var tokenContext = new SecurityTokenContext(
            tokenRequest,
            SigningCredentials: null!,
            EncryptionCredentials: null,
            TokenType: OpenIdProtocol.TokenTypes.AccessToken
        );

        var payloadClaims = new Dictionary<string, object>(StringComparer.Ordinal);
        var command = new GetAccessTokenPayloadClaimsCommand(
            mockContext.Object,
            mockClient.Object,
            tokenContext,
            payloadClaims
        );

        return (command, payloadClaims);
    }

    #endregion

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_WhenSubjectPresent_PopulatesProtocolClaims()
    {
        var (command, payloadClaims) = CreateCommand(
            CreateSubjectAuthentication(),
            ["openid", "api"]
        );

        MockCryptoService
            .Setup(x => x.GenerateKey(It.IsAny<int>(), It.IsAny<string>()))
            .Returns("token-id")
            .Verifiable();

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("token-id", payloadClaims[JoseClaimNames.Payload.Jti]);
        Assert.Equal(TenantId, payloadClaims[JoseClaimNames.Payload.Tid]);
        Assert.Equal(ClientId, payloadClaims[JoseClaimNames.Payload.ClientId]);
        Assert.Equal("openid api", payloadClaims[JoseClaimNames.Payload.Scope]);
    }

    [Fact]
    public async Task HandleAsync_WhenNoSubject_OmitsOfflineAccessScope()
    {
        var (command, payloadClaims) = CreateCommand(
            subjectAuthentication: null,
            ["openid", OpenIdProtocol.ScopeTypes.OfflineAccess]
        );

        MockCryptoService
            .Setup(x => x.GenerateKey(It.IsAny<int>(), It.IsAny<string>()))
            .Returns("token-id")
            .Verifiable();

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("openid", payloadClaims[JoseClaimNames.Payload.Scope]);
    }

    [Fact]
    public async Task HandleAsync_WhenJtiAlreadyPresent_DoesNotRegenerate()
    {
        var (command, payloadClaims) = CreateCommand(CreateSubjectAuthentication(), ["openid"]);
        payloadClaims[JoseClaimNames.Payload.Jti] = "existing-id";

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("existing-id", payloadClaims[JoseClaimNames.Payload.Jti]);
    }

    [Fact]
    public async Task HandleAsync_WhenProofOfPossessionBound_AddsCnfClaim()
    {
        var (command, payloadClaims) = CreateCommand(
            CreateSubjectAuthentication(),
            ["openid"],
            new TokenConfirmation { JwkThumbprint = "jkt-value" }
        );
        payloadClaims[JoseClaimNames.Payload.Jti] = "existing-id";

        await Handler.HandleAsync(command, CancellationToken.None);

        var cnf = Assert.IsAssignableFrom<IReadOnlyDictionary<string, object>>(
            payloadClaims[JoseClaimNames.Payload.Cnf]
        );
        Assert.Equal("jkt-value", cnf[OpenIdProtocol.ConfirmationMethods.JwkThumbprint]);
    }

    [Fact]
    public async Task HandleAsync_WhenSessionPresent_AddsSidClaim()
    {
        var (command, payloadClaims) = CreateCommand(
            CreateSubjectAuthenticationWithSession("session-123"),
            ["openid"]
        );
        payloadClaims[JoseClaimNames.Payload.Jti] = "existing-id";

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("session-123", payloadClaims[JoseClaimNames.Payload.Sid]);
    }

    [Fact]
    public async Task HandleAsync_WhenNoSession_OmitsSid()
    {
        var (command, payloadClaims) = CreateCommand(CreateSubjectAuthentication(), ["openid"]);
        payloadClaims[JoseClaimNames.Payload.Jti] = "existing-id";

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.False(payloadClaims.ContainsKey(JoseClaimNames.Payload.Sid));
    }

    #endregion
}
