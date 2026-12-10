// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using NCode.Jose.Json;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;
using NCode.Secrets.Keys;
using NCode.Secrets.KeyTypes;

namespace NCode.Identity.OpenId.Client.Keys;

/// <summary>
/// Imports the public signature verification keys of a provider's JSON Web Key Set through the registered JSON Web Key
/// projections and secret key types. A set that carries private or symmetric key material is refused as a whole,
/// because a provider must publish public keys only; a key that is merely not usable for verification is skipped.
/// </summary>
internal class ProviderKeySetImporter(
    ISecretKeyTypeCatalog secretKeyTypeCatalog,
    IJsonWebKeyProjectionCatalog jsonWebKeyProjectionCatalog
)
{
    private ISecretKeyTypeCatalog SecretKeyTypeCatalog { get; } = secretKeyTypeCatalog;
    private IJsonWebKeyProjectionCatalog JsonWebKeyProjectionCatalog { get; } =
        jsonWebKeyProjectionCatalog;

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

            // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
            if (
                JsonWebKeyProjectionCatalog.ContainsPrivateKeyMaterial(element)
                || string.Equals(kty, JsonWebKeyTypes.Oct, StringComparison.Ordinal)
            )
            {
                error = "The JSON Web Key Set must not contain private or symmetric key material.";
                return false;
            }

            // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
            if (
                !JsonWebKeyProjectionCatalog.TryCreateJsonWebKey(
                    element,
                    out var jwk,
                    out var projection
                )
            )
                continue;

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
                projection is null
                || !SecretKeyTypeCatalog.TryGet(projection.KeyType, out var descriptor)
                || !descriptor.IsAsymmetric
            )
                continue;

            SecretKey secretKey;
            try
            {
                // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
                var importParameters = projection.ReadPublicKey(element);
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
