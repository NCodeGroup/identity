// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;
using NCode.Secrets.Keys;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Provides the default implementation of <see cref="IPublicJwksReader"/>. Each key is screened for private or
/// symmetric material by the projection catalog's <c>ContainsPrivateKeyMaterial</c>, built by its
/// <c>TryCreateJsonWebKey</c> under the rules of the registered <see cref="IJsonWebKeyProjection"/> its <c>kty</c>
/// names, read by that projection into public material, imported as public material and deserialized as a
/// verification-only secret key.
/// </summary>
internal sealed class DefaultPublicJwksReader(
    IJsonWebKeyProjectionCatalog jsonWebKeyProjectionCatalog,
    ISecretImporter secretImporter,
    ISecretSerializer secretSerializer,
    TimeProvider timeProvider
) : IPublicJwksReader
{
    /// <summary>
    /// The error returned when a key in the set is not a JSON object, or its <c>kty</c> is missing, not a string or
    /// empty.
    /// </summary>
    private const string KeyTypeMemberError =
        "Every key in the JSON Web Key Set must be a JSON object with a 'kty' member.";

    /// <summary>
    /// The error returned when a key in the set carries a member that its key type, or any registered key type when its
    /// <c>kty</c> is not registered, holds private.
    /// </summary>
    private const string PrivateKeyMaterialError =
        "A key in the JSON Web Key Set carries private or symmetric key material.";

    private IJsonWebKeyProjectionCatalog JsonWebKeyProjectionCatalog { get; } =
        jsonWebKeyProjectionCatalog;
    private ISecretImporter SecretImporter { get; } = secretImporter;
    private ISecretSerializer SecretSerializer { get; } = secretSerializer;
    private TimeProvider TimeProvider { get; } = timeProvider;

    /// <inheritdoc />
    public bool TryRead(
        JsonElement jwks,
        [NotNullWhen(true)] out IReadOnlyList<SecretKey>? keys,
        [NotNullWhen(false)] out string? error
    )
    {
        keys = null;

        if (
            jwks.ValueKind != JsonValueKind.Object
            || !jwks.TryGetProperty(JsonWebKeySetParameterNames.Keys, out var array)
            || array.ValueKind != JsonValueKind.Array
            || array.GetArrayLength() == 0
        )
        {
            error = "The JSON Web Key Set must be a JSON object with a non-empty 'keys' array.";
            return false;
        }

        var createdWhen = TimeProvider.GetUtcNow();
        var keyIds = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<SecretKey>();
        foreach (var element in array.EnumerateArray())
        {
            if (!TryReadKey(element, createdWhen, keyIds, out var key, out error))
                return false;

            result.Add(key);
        }

        keys = result;
        error = null;
        return true;
    }

    private bool TryReadKey(
        JsonElement element,
        DateTimeOffset createdWhen,
        HashSet<string> keyIds,
        [NotNullWhen(true)] out SecretKey? key,
        [NotNullWhen(false)] out string? error
    )
    {
        key = null;

        if (element.ValueKind != JsonValueKind.Object)
        {
            error = KeyTypeMemberError;
            return false;
        }

        // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
        if (JsonWebKeyProjectionCatalog.ContainsPrivateKeyMaterial(element))
        {
            error = PrivateKeyMaterialError;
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
        {
            error = KeyTypeMemberError;
            return false;
        }

        if (
            !element.TryGetProperty(JsonWebKeyParameterNames.KeyId, out var kidElement)
            || kidElement.ValueKind != JsonValueKind.String
            || kidElement.GetString() is not { Length: > 0 } kid
        )
        {
            error = "Every key in the JSON Web Key Set must have a 'kid'.";
            return false;
        }

        if (!keyIds.Add(kid))
        {
            error = $"The 'kid' value '{kid}' is not unique within the JSON Web Key Set.";
            return false;
        }

        if (projection is null)
        {
            error = $"The key type '{jwk.KeyType}' is not supported.";
            return false;
        }

        try
        {
            // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
            var importParameters = projection.ReadPublicKey(element);
            var request = new SecretKeyImportRequest
            {
                SecretId = kid,
                KeyId = kid,
                SecretType = projection.KeyType,
                Format = importParameters.Format,
                KeyMaterial = importParameters.KeyMaterial,
                Use = GetString(element, JsonWebKeyParameterNames.PublicKeyUse),
                Algorithm = GetString(element, JsonWebKeyParameterNames.Algorithm),
                CreatedWhen = createdWhen,
                ExpiresWhen = DateTimeOffset.MaxValue,
            };

            var persisted = SecretImporter.ImportSecret(request);
            key = SecretSerializer.DeserializePublicSecret(persisted);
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
            error = $"The key '{kid}' is invalid: {exception.Message}";
            return false;
        }

        error = null;
        return true;
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String
            ? member.GetString()
            : null;
}
