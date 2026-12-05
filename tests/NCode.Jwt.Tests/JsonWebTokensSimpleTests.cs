// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using NCode.Jwt.Encoding;
using NCode.Jwt.Validation;

namespace NCode.Jwt;

public class JsonWebTokensSimpleTests
{
    #region Exception Tests

    [Fact]
    public void JwtValidationException_DefaultConstructor_UsesInvalidTokenCode()
    {
        var exception = new JwtValidationException();

        Assert.Equal(JwtValidationFailureCodes.InvalidToken, exception.FailureCode);
    }

    [Fact]
    public void JwtValidationException_WhenFailureCodeIsSet_ReportsIt()
    {
        var exception = new JwtValidationException("boom")
        {
            FailureCode = JwtValidationFailureCodes.InvalidIssuer,
        };

        Assert.Equal(JwtValidationFailureCodes.InvalidIssuer, exception.FailureCode);
        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public void JwtValidationException_DefaultConstructor_UsesDefaultMessage()
    {
        var exception = new JwtValidationException();

        Assert.Equal("Token validation failed.", exception.Message);
    }

    [Fact]
    public void JwtValidationException_WithMessage_UsesMessage()
    {
        var exception = new JwtValidationException("boom");

        Assert.Equal("boom", exception.Message);
    }

    [Fact]
    public void JwtValidationException_WithInner_PreservesInner()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new JwtValidationException("boom", inner);

        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void JwtDecodeException_DefaultConstructor_UsesDefaultMessage()
    {
        var exception = new JwtDecodeException();

        Assert.Equal(JwtDecodeException.DefaultMessage, exception.Message);
    }

    [Fact]
    public void JwtDecodeException_WithMessageAndInner_Preserves()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new JwtDecodeException("boom", inner);

        Assert.Equal("boom", exception.Message);
        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void JwtDecodeException_DefaultConstructor_UsesInvalidSignatureCode()
    {
        var exception = new JwtDecodeException();

        Assert.Equal(JwtValidationFailureCodes.InvalidSignature, exception.FailureCode);
    }

    [Fact]
    public void JwtDecodeException_WithMessageAndInner_UsesInvalidSignatureCode()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new JwtDecodeException("boom", inner);

        Assert.Equal(JwtValidationFailureCodes.InvalidSignature, exception.FailureCode);
    }

    [Fact]
    public void JwtSecretKeyNotFoundException_DefaultConstructor_HasMessage()
    {
        var exception = new JwtSecretKeyNotFoundException();

        Assert.Contains("No keys were provided", exception.Message);
    }

    [Fact]
    public void JwtSecretKeyNotFoundException_WithMessageAndInner_Preserves()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new JwtSecretKeyNotFoundException("boom", inner);

        Assert.Equal("boom", exception.Message);
        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void JwtSecretKeyNotFoundException_DefaultConstructor_UsesKeyNotFoundCode()
    {
        var exception = new JwtSecretKeyNotFoundException();

        Assert.Equal(JwtValidationFailureCodes.KeyNotFound, exception.FailureCode);
    }

    [Fact]
    public void JwtSecretKeyNotFoundException_WithMessageAndInner_UsesKeyNotFoundCode()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new JwtSecretKeyNotFoundException("boom", inner);

        Assert.Equal(JwtValidationFailureCodes.KeyNotFound, exception.FailureCode);
    }

    #endregion

    #region JwtEncodingParameters Tests

    [Fact]
    public void JwtEncodingParameters_Defaults_AreExpected()
    {
        var parameters = new JwtEncodingParameters();

        Assert.Equal("JWT", parameters.TokenType);
        Assert.True(parameters.AddKeyIdHeader);
        Assert.Null(parameters.SigningCredentials);
        Assert.Null(parameters.EncryptionCredentials);
    }

    #endregion

    #region JwtValidationParameters Tests

    [Fact]
    public void JwtValidationParameters_Defaults_AreExpected()
    {
        var parameters = new JwtValidationParameters();

        Assert.Equal("AuthenticationTypes.Federation", parameters.AuthenticationType);
        Assert.Equal(ClaimsIdentity.DefaultNameClaimType, parameters.NameClaimType);
        Assert.Equal(ClaimsIdentity.DefaultRoleClaimType, parameters.RoleClaimType);
        Assert.Empty(parameters.Requirements);
        Assert.Null(parameters.ValidationKeys);
        Assert.Null(parameters.ResolveValidationKeysAsync);
        Assert.Null(parameters.CreateClaimsIdentityAsync);
        Assert.Equal(TimeSpan.FromMinutes(5.0), parameters.ClockSkew);
    }

    [Fact]
    public void RequireAssertion_AppendsAndReturnsSameInstance()
    {
        var parameters = new JwtValidationParameters();

        var result = parameters.RequireAssertion((_, _) => ValueTask.FromResult(true));

        Assert.Same(parameters, result);
        Assert.Single(parameters.Requirements);
    }

    [Fact]
    public void UseValidationKeys_ReturnsSameInstance()
    {
        var parameters = new JwtValidationParameters();

        var result = parameters.UseValidationKeys([]);

        Assert.Same(parameters, result);
    }

    #endregion

    #region JwtValidationResult Tests

    [Fact]
    public void JwtValidationResult_WhenFailedWithJwtValidationException_ReportsItsFailureCode()
    {
        var parameters = new JwtValidationParameters();
        var exception = new JwtValidationException("boom")
        {
            FailureCode = JwtValidationFailureCodes.Expired,
        };

        var result = JwtValidationResult.Fail(
            parameters,
            parameters.PropertyBag,
            "token",
            exception
        );

        Assert.False(result.IsValid);
        Assert.Equal(JwtValidationFailureCodes.Expired, result.FailureCode);
    }

    [Fact]
    public void JwtValidationResult_WhenFailedWithAnotherException_ReportsInvalidToken()
    {
        var parameters = new JwtValidationParameters();
        var exception = new InvalidOperationException("boom");

        var result = JwtValidationResult.Fail(
            parameters,
            parameters.PropertyBag,
            "token",
            exception
        );

        Assert.False(result.IsValid);
        Assert.Equal(JwtValidationFailureCodes.InvalidToken, result.FailureCode);
    }

    #endregion
}
