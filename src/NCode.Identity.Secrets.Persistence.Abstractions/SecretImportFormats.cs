// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using NCode.Secrets.KeyMaterial;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Contains the import format NCode.Identity reads beyond the formats a key type's descriptor imports
/// (<see cref="SecretKeyImportFormats"/>): a public JSON Web Key, which the key type's JSON Web Key projection reads
/// into the SubjectPublicKeyInfo or leaf certificate its descriptor imports.
/// </summary>
// See ADR-1104.
[PublicAPI]
[ExcludeFromCodeCoverage]
public static class SecretImportFormats
{
    /// <summary>
    /// Indicates that the key material is a public JSON Web Key (RFC 7517), as JSON text.
    /// </summary>
    public const string Jwk = "jwk";
}
