// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;

namespace NCode.Jwt.Validation;

/// <summary>
/// Represents errors that occur when decoding a <c>JSON Web Token (JWT)</c> fails. The failure code defaults to
/// <see cref="JwtValidationFailureCodes.InvalidSignature"/>.
/// </summary>
[PublicAPI]
[Serializable]
public class JwtDecodeException : JwtValidationException
{
    /// <summary>
    /// Contains the default error message for the <see cref="JwtDecodeException"/> class.
    /// </summary>
    public const string DefaultMessage =
        "Token validation failed. Unable to decode the token with any of the provided keys.";

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtDecodeException"/> class with a default error message.
    /// </summary>
    public JwtDecodeException()
        : base(DefaultMessage)
    {
        FailureCode = JwtValidationFailureCodes.InvalidSignature;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtDecodeException"/> class with the specified error message.
    /// </summary>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    public JwtDecodeException(string message)
        : base(message)
    {
        FailureCode = JwtValidationFailureCodes.InvalidSignature;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtDecodeException"/> class with the specified error message and a
    /// reference to the inner exception that is the cause of this exception.
    /// </summary>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    /// <param name="inner">The exception that is the cause of the current exception, or a null reference if no inner
    /// exception is specified.</param>
    public JwtDecodeException(string message, Exception inner)
        : base(message, inner)
    {
        FailureCode = JwtValidationFailureCodes.InvalidSignature;
    }
}
