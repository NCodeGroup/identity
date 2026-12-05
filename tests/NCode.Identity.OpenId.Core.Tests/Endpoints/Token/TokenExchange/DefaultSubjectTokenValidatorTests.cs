// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Moq;
using NCode.Identity.Jwt.Validation;
using NCode.Identity.OpenId.Authentication.Clients;
using NCode.Identity.OpenId.Authentication.Endpoints.Token.TokenExchange;
using NCode.Identity.OpenId.Authentication.Tokens;
using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Messages;
using NCode.Jose;
using Xunit;

namespace NCode.Identity.OpenId.Core.Tests.Endpoints.Token.TokenExchange;

public class DefaultSubjectTokenValidatorTests : BaseTests
{
    private const string Token = "subject-token";
    private const string Subject = "subject-1";

    private Mock<IIssuedTokenValidator> MockIssuedTokenValidator { get; }
    private Mock<OpenIdContext> MockContext { get; }
    private Mock<OpenIdClient> MockClient { get; }
    private Mock<IOpenIdError> MockError { get; }
    private DefaultSubjectTokenValidator Validator { get; }

    public DefaultSubjectTokenValidatorTests()
    {
        MockIssuedTokenValidator = CreateStrictMock<IIssuedTokenValidator>();
        MockContext = CreateStrictMock<OpenIdContext>();
        MockClient = CreateStrictMock<OpenIdClient>();
        MockError = CreateLooseMock<IOpenIdError>();
        SetupErrorFactory();

        Validator = new DefaultSubjectTokenValidator(MockIssuedTokenValidator.Object);
    }

    #region Scaffolding

    // The validator reads the error factory on every path.
    private void SetupErrorFactory()
    {
        var mockErrorFactory = CreateLooseMock<IOpenIdErrorFactory>();
        mockErrorFactory.Setup(x => x.Create(It.IsAny<string>())).Returns(MockError.Object);
        MockContext.SetupGet(x => x.ErrorFactory).Returns(mockErrorFactory.Object).Verifiable();
    }

    private static JwtValidationResult ValidResult() =>
        TestJwtValidationResults.Valid(
            new Dictionary<string, object> { [JoseClaimNames.Payload.Sub] = Subject }
        );

    private void SetupAccessTokenValidation(JwtValidationResult result) =>
        MockIssuedTokenValidator
            .Setup(x =>
                x.ValidateAccessTokenAsync(
                    MockContext.Object,
                    Token,
                    It.Is<AccessTokenValidationOptions>(options =>
                        options.RequiredAudiences.Count == 0
                        && options.AdditionalDecryptionKeys.Count == 0
                    ),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(result)
            .Verifiable();

    private void SetupIdTokenValidation(JwtValidationResult result) =>
        MockIssuedTokenValidator
            .Setup(x =>
                x.ValidateIdTokenAsync(MockContext.Object, Token, It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(result)
            .Verifiable();

    private async ValueTask<SubjectTokenValidationResult> ValidateAsync(
        string tokenTypeIdentifier,
        CancellationToken cancellationToken
    ) =>
        await Validator.ValidateAsync(
            MockContext.Object,
            MockClient.Object,
            Token,
            tokenTypeIdentifier,
            cancellationToken
        );

    #endregion

    #region ValidateAsync Tests

    [Fact]
    public async Task ValidateAsync_WhenTokenTypeNotJwt_ReturnsFailWithoutValidatingJwt()
    {
        var result = await ValidateAsync(
            "urn:ietf:params:oauth:token-type:saml2",
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Same(MockError.Object, result.Error);
    }

    [Fact]
    public async Task ValidateAsync_WhenAnAccessTokenIsValid_ReturnsItsPrincipal()
    {
        SetupAccessTokenValidation(ValidResult());

        var result = await ValidateAsync(
            OpenIdProtocol.TokenTypeIdentifiers.AccessToken,
            CancellationToken.None
        );

        Assert.True(result.IsValid);
        Assert.Equal(Subject, result.Principal?.FindFirst(JoseClaimNames.Payload.Sub)?.Value);
        Assert.Equal(OpenIdProtocol.TokenTypeIdentifiers.AccessToken, result.TokenTypeIdentifier);
    }

    [Fact]
    public async Task ValidateAsync_WhenAnAccessTokenIsInvalid_FailsWithoutTryingTheIdTokenPolicy()
    {
        SetupAccessTokenValidation(TestJwtValidationResults.Invalid(Token));

        var result = await ValidateAsync(
            OpenIdProtocol.TokenTypeIdentifiers.AccessToken,
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Same(MockError.Object, result.Error);
    }

    [Fact]
    public async Task ValidateAsync_WhenAnIdTokenIsValid_ReturnsItsPrincipal()
    {
        SetupIdTokenValidation(ValidResult());

        var result = await ValidateAsync(
            OpenIdProtocol.TokenTypeIdentifiers.IdToken,
            CancellationToken.None
        );

        Assert.True(result.IsValid);
        Assert.Equal(Subject, result.Principal?.FindFirst(JoseClaimNames.Payload.Sub)?.Value);
    }

    [Fact]
    public async Task ValidateAsync_WhenAJwtIsAnAccessToken_DoesNotTryTheIdTokenPolicy()
    {
        SetupAccessTokenValidation(ValidResult());

        var result = await ValidateAsync(
            OpenIdProtocol.TokenTypeIdentifiers.Jwt,
            CancellationToken.None
        );

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateAsync_WhenAJwtIsAnIdToken_AcceptsIt()
    {
        SetupAccessTokenValidation(TestJwtValidationResults.Invalid(Token));
        SetupIdTokenValidation(ValidResult());

        var result = await ValidateAsync(
            OpenIdProtocol.TokenTypeIdentifiers.Jwt,
            CancellationToken.None
        );

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task ValidateAsync_WhenAJwtIsNeitherAnAccessTokenNorAnIdToken_Fails()
    {
        SetupAccessTokenValidation(TestJwtValidationResults.Invalid(Token));
        SetupIdTokenValidation(TestJwtValidationResults.Invalid(Token));

        var result = await ValidateAsync(
            OpenIdProtocol.TokenTypeIdentifiers.Jwt,
            CancellationToken.None
        );

        Assert.False(result.IsValid);
        Assert.Same(MockError.Object, result.Error);
    }

    #endregion
}
