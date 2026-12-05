// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using Moq;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Authentication.Tokens.Commands;
using NCode.Identity.OpenId.Authentication.Tokens.Handlers;
using NCode.Identity.OpenId.Authentication.Tokens.Models;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.Secrets.Keys;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.Credentials;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Tokens.Handlers;

public class DefaultGetIdTokenPayloadClaimsHandlerTests : BaseTests
{
    private const string ClientId = "client-1";

    private static DateTimeOffset CreatedWhen { get; } =
        DateTimeOffset.Parse("2025-01-01T00:00:00Z", CultureInfo.InvariantCulture);

    private Mock<ISessionService> MockSessionService { get; }
    private DefaultGetIdTokenPayloadClaimsHandler Handler { get; }

    public DefaultGetIdTokenPayloadClaimsHandlerTests()
    {
        MockSessionService = CreateStrictMock<ISessionService>();
        Handler = new DefaultGetIdTokenPayloadClaimsHandler(MockSessionService.Object);
    }

    #region Scaffolding

    private (
        GetIdTokenPayloadClaimsCommand command,
        Dictionary<string, object> payloadClaims
    ) CreateCommand(
        CreateSecurityTokenRequest tokenRequest,
        HashFunctionDelegate? tokenHashFunction = null,
        int tokenHashSizeBytes = 32
    )
    {
        HashFunctionDelegate sha256 = SHA256.TryHashData;

        var mockContext = CreateStrictMock<OpenIdContext>();
        var mockClient = CreateStrictMock<OpenIdClient>();
        var mockSigAlg = CreateStrictMock<SignatureAlgorithm>();

        mockClient.SetupGet(x => x.ClientId).Returns(ClientId).Verifiable();
        mockSigAlg
            .Setup(x => x.GetTokenHashFunction(It.IsAny<SecretKey>(), out tokenHashSizeBytes))
            .Returns(tokenHashFunction ?? sha256)
            .Verifiable();

        var signingCredentials = new JoseSigningCredentials(SecretKey: null!, mockSigAlg.Object);
        var tokenContext = new SecurityTokenContext(
            tokenRequest,
            signingCredentials,
            EncryptionCredentials: null,
            TokenType: OpenIdProtocol.TokenTypes.IdToken
        );

        var payloadClaims = new Dictionary<string, object>(StringComparer.Ordinal);
        var command = new GetIdTokenPayloadClaimsCommand(
            mockContext.Object,
            mockClient.Object,
            tokenContext,
            payloadClaims
        );

        return (command, payloadClaims);
    }

    private static CreateSecurityTokenRequest CreateTokenRequest(
        string? nonce = null,
        string? authorizationCode = null,
        string? accessToken = null,
        string? state = null
    )
    {
        IReadOnlyList<string> scopes = ["openid"];
        return new CreateSecurityTokenRequest
        {
            CreatedWhen = CreatedWhen,
            GrantType = OpenIdProtocol.GrantTypes.AuthorizationCode,
            OriginalScopes = scopes,
            EffectiveScopes = scopes,
            Nonce = nonce,
            AuthorizationCode = authorizationCode,
            AccessToken = accessToken,
            State = state,
        };
    }

    #endregion

    #region HandleAsync Tests

    [Fact]
    public async Task HandleAsync_Always_PopulatesAzpButNotTidOrClientId()
    {
        var (command, payloadClaims) = CreateCommand(CreateTokenRequest());

        await Handler.HandleAsync(command, CancellationToken.None);

        // 'tid' and 'client_id' are access-token claims (RFC 9068), not ID-token claims; only 'azp' identifies the
        // client in the ID token (OIDC Core §2).
        Assert.Equal(ClientId, payloadClaims[JoseClaimNames.Payload.Azp]);
        Assert.False(payloadClaims.ContainsKey(JoseClaimNames.Payload.Tid));
        Assert.False(payloadClaims.ContainsKey(JoseClaimNames.Payload.ClientId));
        Assert.False(payloadClaims.ContainsKey(JoseClaimNames.Payload.Nonce));
        Assert.False(payloadClaims.ContainsKey(JoseClaimNames.Payload.CHash));
    }

    [Fact]
    public async Task HandleAsync_WhenNoncePresent_SetsNonce()
    {
        var (command, payloadClaims) = CreateCommand(CreateTokenRequest(nonce: "nonce-value"));

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("nonce-value", payloadClaims[JoseClaimNames.Payload.Nonce]);
    }

    [Fact]
    public async Task HandleAsync_WhenCodeTokenState_SetsParameterHashes()
    {
        var (command, payloadClaims) = CreateCommand(
            CreateTokenRequest(
                authorizationCode: "auth-code",
                accessToken: "access-token",
                state: "state-value"
            )
        );

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.True(payloadClaims.ContainsKey(JoseClaimNames.Payload.CHash));
        Assert.True(payloadClaims.ContainsKey(JoseClaimNames.Payload.AtHash));
        Assert.True(payloadClaims.ContainsKey(JoseClaimNames.Payload.SHash));
    }

    [Fact]
    public async Task HandleAsync_WhenAccessToken_UsesAlgorithmTokenHashFunction()
    {
        HashFunctionDelegate fake = (
            ReadOnlySpan<byte> source,
            Span<byte> destination,
            out int bytesWritten
        ) =>
        {
            destination[..4].Fill(0x01);
            bytesWritten = 4;
            return true;
        };

        var (command, payloadClaims) = CreateCommand(
            CreateTokenRequest(accessToken: "access-token"),
            fake,
            tokenHashSizeBytes: 4
        );

        await Handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal("AQE", payloadClaims[JoseClaimNames.Payload.AtHash]);
    }

    #endregion
}
