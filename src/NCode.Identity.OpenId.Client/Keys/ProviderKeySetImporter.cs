// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using NCode.Buffers;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.KeyTypes;

namespace NCode.Identity.OpenId.Client.Keys;

/// <summary>
/// Imports the public signature verification keys of a provider's JSON Web Key Set through the registered secret key
/// types. A set that carries private or symmetric key material is refused as a whole, because a provider must publish
/// public keys only; a key that is merely not usable for verification is skipped.
/// </summary>
internal class ProviderKeySetImporter(ISecretKeyTypeCatalog secretKeyTypeCatalog)
{
    private ISecretKeyTypeCatalog SecretKeyTypeCatalog { get; } = secretKeyTypeCatalog;

    /// <summary>
    /// Imports the verification keys of the specified JSON Web Key Set.
    /// </summary>
    public bool TryImport(
        JsonElement keySet,
        [NotNullWhen(true)] out List<SecretKey>? keys,
        [NotNullWhen(false)] out string? error
    )
    {
        keys = null;

        if (
            keySet.ValueKind != JsonValueKind.Object
            || !keySet.TryGetProperty(JsonWebKeySetParameterNames.Keys, out var keysElement)
            || keysElement.ValueKind != JsonValueKind.Array
        )
        {
            error = "The JSON Web Key Set is not an object with a 'keys' array.";
            return false;
        }

        var imported = new List<SecretKey>();
        var keyIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var element in keysElement.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object)
                continue;

            JsonWebKey jwk;
            ISecretKeyTypeDescriptor? descriptor;
            try
            {
                jwk = new JsonWebKey(element);
                SecretKeyTypeCatalog.TryGetByJwkKeyType(jwk.KeyType, out descriptor);
                if (descriptor?.JwkKeyType is { } jwkKeyType)
                    jwk = new JsonWebKey(element, jwkKeyType);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (
                jwk.ContainsPrivateKeyMaterial
                || string.Equals(jwk.KeyType, JsonWebKeyTypes.Oct, StringComparison.Ordinal)
            )
            {
                error = "The JSON Web Key Set must not contain private or symmetric key material.";
                return false;
            }

            if (
                jwk.PublicKeyUse is { } use
                && !string.Equals(use, JsonWebKeyUses.Signature, StringComparison.Ordinal)
            )
                continue;

            if (
                jwk.KeyOperations is { } operations
                && !operations.Contains(JsonWebKeyOperations.Verify, StringComparer.Ordinal)
            )
                continue;

            if (
                descriptor is null
                || !descriptor.IsAsymmetric
                || !descriptor.PublicKeyImportFormats.Contains(SecretKeyImportFormats.Jwk)
            )
                continue;

            SecretKey secretKey;
            try
            {
                using var keyMaterial = BufferFactory.CreateContiguousBufferWriter(
                    isSensitive: false
                );
                IBufferWriter<byte> keyMaterialWriter = keyMaterial;
                var importParameters = new SecretKeyImportParameters
                {
                    Format = SecretKeyImportFormats.Jwk,
                    KeyMaterial = element.GetRawText(),
                };
                var importedMaterial = descriptor.ImportPublicKeyMaterial(
                    importParameters,
                    ref keyMaterialWriter
                );
                var keyMetadata = new KeyMetadata
                {
                    KeyId = jwk.KeyId,
                    Use = jwk.PublicKeyUse,
                    Algorithm = jwk.Algorithm,
                };
                secretKey = descriptor.DeserializeKeyMaterial(
                    keyMetadata,
                    importedMaterial.SecretEncoding,
                    keyMaterial.WrittenSpan
                );
            }
            catch (Exception exception)
                when (exception
                        is ArgumentException
                            or FormatException
                            or JsonException
                            or NotSupportedException
                            or CryptographicException
                )
            {
                continue;
            }

            if (jwk.KeyId is { } keyId && !keyIds.Add(keyId))
            {
                error = "The JSON Web Key Set contains more than one key with the same 'kid'.";
                return false;
            }

            imported.Add(secretKey);
        }

        if (imported.Count == 0)
        {
            error = "The JSON Web Key Set contains no usable signature verification key.";
            return false;
        }

        keys = imported;
        error = null;
        return true;
    }
}
