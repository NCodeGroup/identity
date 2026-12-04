// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using JetBrains.Annotations;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Secrets.KeyTypes;

/// <summary>
/// Describes a single secret key type (for example <c>symmetric</c>, <c>rsa</c>, or <c>ecc</c>) and its intrinsic
/// capabilities. The set of registered descriptors is the single source of truth for which key types exist, how their
/// key sizes are validated, how their material is generated, imported, deserialized, and which expose exportable
/// public-key material.
/// </summary>
// See ADR-1067.
[PublicAPI]
public interface ISecretKeyTypeDescriptor
{
    /// <summary>
    /// Gets the key-type identifier this descriptor handles. See <see cref="SecretKeyTypes"/>.
    /// </summary>
    string KeyType { get; }

    /// <summary>
    /// Gets the runtime <see cref="SecretKey"/> CLR type that keys of this type are represented by (for example
    /// <see cref="RsaSecretKey"/>). Used to validate algorithm compatibility.
    /// </summary>
    Type KeyClrType { get; }

    /// <summary>
    /// Gets the JSON Web Key key type of keys of this type: its <c>kty</c> name, its RFC 7638 thumbprint members and
    /// its private members. Returns <c>null</c> when keys of this type have no JSON Web Key form. A key supplied as a
    /// JSON Web Key is matched to its descriptor by <see cref="JsonWebKeyTypeDescriptor.Name"/>. A key type a package
    /// contributes supplies its own descriptor.
    /// </summary>
    // See ADR-1119.
    JsonWebKeyTypeDescriptor? JwkKeyType { get; }

    /// <summary>
    /// Gets a value indicating whether this key type uses asymmetric cryptography (its <see cref="KeyClrType"/> derives
    /// from <see cref="AsymmetricSecretKey"/>).
    /// </summary>
    bool IsAsymmetric { get; }

    /// <summary>
    /// Gets a value indicating whether keys of this type expose exportable public-key material (JWK and PEM). Always
    /// <c>false</c> for symmetric types.
    /// </summary>
    bool SupportsPublicKeyExport { get; }

    /// <summary>
    /// Gets the formats in which this key type imports caller-supplied public key material, from
    /// <see cref="SecretKeyImportFormats"/> or a key type's own names; empty when the type imports none. Always empty
    /// for symmetric types.
    /// </summary>
    // See ADR-1104.
    IReadOnlyCollection<string> PublicKeyImportFormats { get; }

    /// <summary>
    /// Validates the requested generation parameters for this key type, returning <c>null</c> when valid or a
    /// human-readable reason when invalid.
    /// </summary>
    /// <param name="parameters">The requested generation parameters.</param>
    /// <returns><c>null</c> when the parameters are valid; otherwise a human-readable rejection reason.</returns>
    string? ValidateGeneration(SecretKeyGenerationParameters parameters);

    /// <summary>
    /// Generates fresh key material for this key type from the requested parameters, writes the raw private key, in the
    /// returned encoding, to <paramref name="keyMaterial"/>, and describes it. Throws when the parameters are invalid.
    /// </summary>
    /// <param name="parameters">The requested generation parameters.</param>
    /// <param name="keyMaterial">The writer that receives the raw private key, rented as sensitive.</param>
    /// <typeparam name="TWriter">The type of the writer.</typeparam>
    /// <returns>The description of the generated key material.</returns>
    GeneratedSecretKeyMaterial GenerateKeyMaterial<TWriter>(
        SecretKeyGenerationParameters parameters,
        ref TWriter keyMaterial
    )
        where TWriter : IBufferWriter<byte>, allows ref struct;

    /// <summary>
    /// Parses and validates the caller-supplied <b>public</b> key material for this key type, writes its canonical DER,
    /// in the returned encoding, to <paramref name="keyMaterial"/>, and describes it. Throws
    /// <see cref="System.ArgumentException"/> when the material is malformed, carries a private key, does not match
    /// this key type, or is in a format outside <see cref="PublicKeyImportFormats"/>; throws
    /// <see cref="System.NotSupportedException"/> when <see cref="PublicKeyImportFormats"/> is empty.
    /// </summary>
    /// <param name="parameters">The caller-supplied material to import.</param>
    /// <param name="keyMaterial">The writer that receives the canonical public-key DER.</param>
    /// <typeparam name="TWriter">The type of the writer.</typeparam>
    /// <returns>The description of the imported key material.</returns>
    // See ADR-1104.
    ImportedSecretKeyMaterial ImportPublicKeyMaterial<TWriter>(
        SecretKeyImportParameters parameters,
        ref TWriter keyMaterial
    )
        where TWriter : IBufferWriter<byte>, allows ref struct;

    /// <summary>
    /// Deserializes the unprotected stored key material for this key type into a <see cref="SecretKey"/>, using the
    /// stored <paramref name="secretEncoding"/> to decode the bytes.
    /// </summary>
    /// <param name="metadata">The <see cref="KeyMetadata"/> for the secret key.</param>
    /// <param name="secretEncoding">The stored encoding of the material. See <see cref="SecretEncodings"/>.</param>
    /// <param name="keyMaterial">The unprotected stored key material.</param>
    /// <returns>The deserialized <see cref="SecretKey"/>.</returns>
    // See ADR-1104.
    SecretKey DeserializeKeyMaterial(
        KeyMetadata metadata,
        string secretEncoding,
        ReadOnlySpan<byte> keyMaterial
    );

    /// <summary>
    /// Exports the <b>public</b> material of the specified key as a <c>JSON Web Key</c> and a
    /// <c>SubjectPublicKeyInfo</c> PEM, or returns <c>null</c> when the key has no exportable public material (for
    /// example a symmetric key, or an elliptic-curve key whose curve is not in the catalog).
    /// </summary>
    /// <param name="secretKey">The <see cref="SecretKey"/> whose public material to export.</param>
    /// <returns>The exported public material, or <c>null</c> when none is available.</returns>
    // See ADR-1104.
    ExportedPublicKey? ExportPublicKey(SecretKey secretKey);
}
