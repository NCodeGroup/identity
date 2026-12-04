// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using NCode.Identity.Secrets.KeyTypes;

namespace NCode.Identity.Secrets.KeyMaterial;

/// <summary>
/// Describes the caller-supplied <b>public</b> key material a <see cref="ISecretKeyTypeDescriptor"/> imported and wrote
/// to its caller's writer.
/// </summary>
// See ADR-1104.
[PublicAPI]
[ExcludeFromCodeCoverage]
public sealed class ImportedSecretKeyMaterial
{
    /// <summary>
    /// Gets the actual size, in bits, of the imported key material.
    /// </summary>
    public required int KeySizeBits { get; init; }

    /// <summary>
    /// Gets the encoding of the stored material. See <see cref="SecretEncodings"/> for possible values.
    /// </summary>
    public required string SecretEncoding { get; init; }
}
