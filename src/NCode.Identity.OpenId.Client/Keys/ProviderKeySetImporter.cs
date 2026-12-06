// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using NCode.Jose.Json;
using NCode.Jose.Secrets.KeyMaterial;
using NCode.Jose.Secrets.Keys;
using NCode.Jose.Secrets.KeyTypes;
using NCode.Jwk;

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

            element.TryGetPropertyValue<string>(JsonWebKeyParameterNames.KeyType, out var kty);

            // See NCodeGroup/Jose ADR-1584: https://github.com/NCodeGroup/Jose/blob/v0.6.0/docs/decisions/1584-the-key-type-catalog-screens-a-json-web-key-element-for-private-material-and-one-without-a-registered-kty-fails-closed.md
            if (
                SecretKeyTypeCatalog.ContainsPrivateKeyMaterial(element)
                || string.Equals(kty, JsonWebKeyTypes.Oct, StringComparison.Ordinal)
            )
            {
                error = "The JSON Web Key Set must not contain private or symmetric key material.";
                return false;
            }

            ISecretKeyTypeDescriptor? descriptor = null;
            if (!string.IsNullOrEmpty(kty))
                SecretKeyTypeCatalog.TryGetByJwkKeyType(kty, out descriptor);

            JsonWebKey jwk;
            try
            {
                jwk = descriptor?.JwkKeyType is { } jwkKeyType
                    ? new JsonWebKey(element, jwkKeyType)
                    : new JsonWebKey(element);
            }
            catch (ArgumentException)
            {
                continue;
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
                var importParameters = new SecretKeyImportParameters
                {
                    Format = SecretKeyImportFormats.Jwk,
                    KeyMaterial = element.GetRawText(),
                };
                var keyMetadata = new KeyMetadata
                {
                    KeyId = jwk.KeyId,
                    Use = jwk.PublicKeyUse,
                    Algorithm = jwk.Algorithm,
                };
                secretKey = descriptor.ImportPublicKey(keyMetadata, importParameters);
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
