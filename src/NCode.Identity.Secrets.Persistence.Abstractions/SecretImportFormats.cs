// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using NCode.Secrets.KeyMaterial;
using NCode.Secrets.KeyTypes;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Contains the import format NCode.Identity reads beyond the formats a key type's descriptor imports
/// (<see cref="SecretKeyImportFormats"/>): a public JSON Web Key, which the key type's JSON Web Key projection reads
/// into the SubjectPublicKeyInfo or leaf certificate its descriptor imports.
/// </summary>
// See ADR-1104.
[PublicAPI]
public static class SecretImportFormats
{
    /// <summary>
    /// Indicates that the key material is a public JSON Web Key (RFC 7517), as JSON text.
    /// </summary>
    public const string Jwk = "jwk";

    /// <summary>
    /// Gets the public key formats an importer that reads JSON Web Keys accepts for a key type: <see cref="Jwk"/> first
    /// when a JSON Web Key projection is registered for the type, then the formats its descriptor imports.
    /// </summary>
    /// <param name="descriptor">The key type's descriptor.</param>
    /// <param name="hasJsonWebKeyProjection"><c>true</c> when a JSON Web Key projection is registered for the key
    /// type.</param>
    /// <returns>The formats the importer accepts, in the order an error lists them.</returns>
    public static IReadOnlyCollection<string> GetPublicKeyImportFormats(
        ISecretKeyTypeDescriptor descriptor,
        bool hasJsonWebKeyProjection
    )
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        return hasJsonWebKeyProjection
            ? [Jwk, .. descriptor.PublicKeyImportFormats]
            : descriptor.PublicKeyImportFormats;
    }
}
