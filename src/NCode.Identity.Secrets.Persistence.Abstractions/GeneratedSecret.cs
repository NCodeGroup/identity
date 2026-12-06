// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using NCode.Buffers;
using NCode.Identity.Secrets.Persistence.DataContracts;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Contains the result of generating a new secret: the data-protected <see cref="PersistedSecret"/> ready to persist,
/// and the one-time unprotected key material for secrets whose value an external party must hold. The instance owns its
/// <see cref="SecretMaterial"/>, and disposing it zeroes that material.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class GeneratedSecret : IDisposable
{
    /// <summary>
    /// Gets the generated <see cref="PersistedSecret"/> with data-protected key material, ready to be persisted.
    /// </summary>
    public required PersistedSecret Secret { get; init; }

    /// <summary>
    /// Gets the one-time unprotected key material as text in a <see cref="Secret{T}"/>, which never prints it and is
    /// zeroed when this instance is disposed, or <c>null</c> when the secret has no externally-held material to reveal:
    /// the base64url text of a generated symmetric key, or the URL-safe string of a generated shared secret. Asymmetric
    /// private keys are never surfaced. The value exists only in memory and is never persisted.
    /// </summary>
    // See ADR-1050.
    public required Secret<char>? SecretMaterial { get; init; }

    /// <summary>
    /// Zeroes and releases the <see cref="SecretMaterial"/>. Calling this method more than once has no further effect.
    /// </summary>
    public void Dispose() => SecretMaterial?.Dispose();
}
