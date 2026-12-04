// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using JetBrains.Annotations;

namespace NCode.Identity.Secrets.KeyMaterial;

/// <summary>
/// Protects a secret key's private material while the key is held in memory, and unprotects it for each use. Every key
/// that holds private material keeps only its protected form; its plaintext exists only in a destination its caller
/// rents as sensitive, for one operation. A host supplies its own protection by registering an implementation before
/// <c>AddSecretsLibrary()</c>.
/// </summary>
// See ADR-1540.
[PublicAPI]
public interface ISecretKeyMaterialProtector
{
    /// <summary>
    /// Gets the number of bytes <see cref="Protect"/> writes for plaintext of the given length.
    /// </summary>
    /// <param name="plaintextLength">The length, in bytes, of the plaintext.</param>
    /// <returns>The length, in bytes, of the protected form.</returns>
    int GetProtectedLength(int plaintextLength);

    /// <summary>
    /// Protects the plaintext and writes its protected form to the destination.
    /// </summary>
    /// <param name="plaintext">The plaintext to protect.</param>
    /// <param name="destination">The destination for the protected form. It must have room for at least
    /// <see cref="GetProtectedLength"/> bytes.</param>
    /// <returns>The number of bytes written to the destination.</returns>
    int Protect(ReadOnlySpan<byte> plaintext, Span<byte> destination);

    /// <summary>
    /// Gets the number of bytes <see cref="Unprotect"/> writes for protected data of the given length.
    /// </summary>
    /// <param name="protectedLength">The length, in bytes, of the protected data.</param>
    /// <returns>The length, in bytes, of the plaintext.</returns>
    /// <exception cref="CryptographicException">The protected data is shorter than the protector's
    /// overhead.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The protected length is negative.</exception>
    int GetPlaintextLength(int protectedLength);

    /// <summary>
    /// Unprotects the protected data and writes its plaintext to the destination.
    /// </summary>
    /// <param name="protectedData">The protected data to unprotect.</param>
    /// <param name="destination">The destination for the plaintext. It must have room for at least
    /// <see cref="GetPlaintextLength"/> bytes.</param>
    /// <returns>The number of bytes written to the destination.</returns>
    /// <exception cref="CryptographicException">The protected data does not authenticate.</exception>
    int Unprotect(ReadOnlySpan<byte> protectedData, Span<byte> destination);
}
