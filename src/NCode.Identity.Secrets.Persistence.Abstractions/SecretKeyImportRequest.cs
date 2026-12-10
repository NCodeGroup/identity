// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Contains the metadata and caller-supplied <b>public</b> key material used to import a new
/// <see cref="PersistedSecret"/>. Only public asymmetric material is accepted; private or symmetric material is
/// rejected by the resolved <c>ISecretKeyTypeDescriptor</c>.
/// </summary>
// See ADR-1104.
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class SecretKeyImportRequest
{
    /// <summary>
    /// Gets the natural identifier to assign to the imported secret.
    /// </summary>
    public required string SecretId { get; init; }

    /// <summary>
    /// Gets the key identifier (<c>kid</c>) to select the imported key by, or <c>null</c> to identify the key by its
    /// <see cref="SecretId"/>.
    /// </summary>
    public string? KeyId { get; init; }

    /// <summary>
    /// Gets the secret type (crypto family) to import the material as, which selects the
    /// <c>ISecretKeyTypeDescriptor</c> that parses it. See <c>SecretKeyTypes</c>.
    /// </summary>
    public required string SecretType { get; init; }

    /// <summary>
    /// Gets the name of the encoding of the supplied <see cref="KeyMaterial"/>, such as a
    /// <see cref="SecretKeyImportFormats"/> name, or <see cref="SecretImportFormats.Jwk"/> for an importer that reads
    /// JSON Web Keys, such as <c>IClientKeyImporter</c>. It must be one of the formats the secret type imports.
    /// </summary>
    public required string Format { get; init; }

    /// <summary>
    /// Gets the caller-supplied public key material, encoded per <see cref="Format"/> (JWK JSON text, PEM text, or
    /// base64 DER for a certificate).
    /// </summary>
    public required string KeyMaterial { get; init; }

    /// <summary>
    /// Gets the intended use for the imported secret, or <c>null</c> for any compatible use.
    /// See <c>SecretKeyUses</c> for possible values.
    /// </summary>
    public required string? Use { get; init; }

    /// <summary>
    /// Gets the intended algorithm for the imported secret, or <c>null</c> for any compatible algorithm.
    /// </summary>
    public required string? Algorithm { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the imported secret is considered created.
    /// </summary>
    public required DateTimeOffset CreatedWhen { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the imported secret expires and is no longer valid.
    /// </summary>
    public required DateTimeOffset ExpiresWhen { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the imported key starts to sign or encrypt, or <c>null</c> to activate it
    /// when it is created. A key published ahead of its use names a later instant. Never before
    /// <see cref="CreatedWhen"/>.
    /// </summary>
    // See ADR-1403.
    public DateTimeOffset? ActivatesWhen { get; init; }

    /// <summary>
    /// Gets the <see cref="DateTimeOffset"/> when the imported key stops signing or encrypting while it still verifies or
    /// decrypts, or <c>null</c> to retire it when it expires. Never before <see cref="ActivatesWhen"/>, never after
    /// <see cref="ExpiresWhen"/>.
    /// </summary>
    // See ADR-1403.
    public DateTimeOffset? RetiresWhen { get; init; }
}
