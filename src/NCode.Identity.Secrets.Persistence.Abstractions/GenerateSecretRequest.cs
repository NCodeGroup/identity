// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Jose.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Contains the metadata used to generate a new <see cref="PersistedSecret"/> whose key material is created
/// server-side and never supplied by the caller.
/// </summary>
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class GenerateSecretRequest
{
    /// <summary>
    /// Gets the natural identifier to assign to the generated secret.
    /// </summary>
    public required string SecretId { get; init; }

    /// <summary>
    /// Gets the type of secret to generate. See <see cref="SecretTypes"/> for the supported values.
    /// </summary>
    public required string SecretType { get; init; }

    /// <summary>
    /// Gets the parameters the key material is generated with: its size, in bits, and, for a key type with curves, the
    /// curve. For a shared secret the size is the entropy of the opaque string, and no curve applies.
    /// </summary>
    public required SecretKeyGenerationParameters GenerationParameters { get; init; }

    /// <summary>
    /// Gets the intended use for the generated secret, or <c>null</c> for any compatible use.
    /// See <c>SecretKeyUses</c> for possible values.
    /// </summary>
    public required string? Use { get; init; }

    /// <summary>
    /// Gets the intended algorithm for the generated secret, or <c>null</c> for any compatible algorithm.
    /// </summary>
    public required string? Algorithm { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the generated secret is considered created.
    /// </summary>
    public required DateTimeOffset CreatedWhen { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the generated secret expires and is no longer valid.
    /// </summary>
    public required DateTimeOffset ExpiresWhen { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the generated secret starts to sign or encrypt, or <c>null</c> to activate it
    /// when it is created. A key published ahead of its use names a later instant. Never before
    /// <see cref="CreatedWhen"/>.
    /// </summary>
    // See ADR-1403.
    public DateTimeOffset? ActivatesWhen { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the generated secret stops signing or encrypting while it still verifies or
    /// decrypts, or <c>null</c> to retire it when it expires. Never before <see cref="ActivatesWhen"/>, never after
    /// <see cref="ExpiresWhen"/>.
    /// </summary>
    // See ADR-1403.
    public DateTimeOffset? RetiresWhen { get; init; }

    /// <summary>
    /// Gets the name of the component that manages the generated secret's lifecycle on its own, or <c>null</c> when
    /// the secret keeps the lifecycle this request gives it. See <see cref="PersistedSecret.ManagedBy"/>.
    /// </summary>
    // See ADR-1404.
    public string? ManagedBy { get; init; }
}
