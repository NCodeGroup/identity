// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using NCode.Identity.Cryptography;
using NCode.Identity.OpenId.Authentication.Logging;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Jose.Algorithms;
using NCode.Jose.Json;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;
using NCode.Secrets;
using NCode.Secrets.KeyTypes;

namespace NCode.Identity.OpenId.Authentication.Clients;

/// <summary>
/// Provides the default implementation of <see cref="IClientKeyImporter"/>. A key is built by the JSON Web Key
/// projection catalog's <c>TryCreateJsonWebKey</c> under the rules of the registered
/// <see cref="IJsonWebKeyProjection"/> its JSON Web Key <c>kty</c> names, its material is read by that projection into
/// the format the key type's <see cref="ISecretKeyTypeDescriptor"/> imports (which refuses private material), and its
/// declared <c>alg</c> is checked against the registered algorithms, so a key type or algorithm a package registers is
/// accepted without changes here.
/// </summary>
// See ADR-1161.
internal class DefaultClientKeyImporter(
    ILogger<DefaultClientKeyImporter> logger,
    ICryptoService cryptoService,
    ISecretKeyTypeCatalog secretKeyTypeCatalog,
    IJsonWebKeyProjectionCatalog jsonWebKeyProjectionCatalog,
    ISecretImporter secretImporter,
    ISecretSerializer secretSerializer,
    IAlgorithmCollectionProvider algorithmCollectionProvider
) : IClientKeyImporter
{
    private const string KeyTypeMemberError =
        "Every key in the JSON Web Key Set must be a JSON object with a 'kty' member.";

    // RFC 7517 §4.3: the key operations that belong to each public key use. An operation outside both is not judged.
    private static FrozenSet<string> SignatureOperations { get; } =
        new[] { JsonWebKeyOperations.Sign, JsonWebKeyOperations.Verify }.ToFrozenSet(
            StringComparer.Ordinal
        );

    private static FrozenSet<string> EncryptionOperations { get; } =
        new[]
        {
            JsonWebKeyOperations.Encrypt,
            JsonWebKeyOperations.Decrypt,
            JsonWebKeyOperations.WrapKey,
            JsonWebKeyOperations.UnwrapKey,
            JsonWebKeyOperations.DeriveKey,
            JsonWebKeyOperations.DeriveBits,
        }.ToFrozenSet(StringComparer.Ordinal);

    private ILogger<DefaultClientKeyImporter> Logger { get; } = logger;
    private ICryptoService CryptoService { get; } = cryptoService;
    private ISecretKeyTypeCatalog SecretKeyTypeCatalog { get; } = secretKeyTypeCatalog;
    private IJsonWebKeyProjectionCatalog JsonWebKeyProjectionCatalog { get; } =
        jsonWebKeyProjectionCatalog;
    private ISecretImporter SecretImporter { get; } = secretImporter;
    private ISecretSerializer SecretSerializer { get; } = secretSerializer;
    private IAlgorithmCollectionProvider AlgorithmCollectionProvider { get; } =
        algorithmCollectionProvider;

    /// <inheritdoc />
    public bool TryImportRegisteredKeySet(
        JsonElement keySet,
        DateTimeOffset createdWhen,
        [NotNullWhen(true)] out IReadOnlyList<PersistedSecret>? secrets,
        [NotNullWhen(false)] out string? error
    )
    {
        secrets = null;
        if (!TryGetKeys(keySet, out var keys, out error))
            return false;

        var imported = new List<PersistedSecret>();
        var keyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in keys.EnumerateArray())
        {
            if (TryFindPrivateKeyMaterial(element, out error))
                return false;

            if (!TryGetKey(element, out var key, out var projection))
            {
                error = KeyTypeMemberError;
                return false;
            }

            if (!TryNameKey(key, out var named, out error))
                return false;

            if (!TryImportSetKey(named, projection, createdWhen, out var secret, out error))
                return false;

            if (!keyIds.Add(named.KeyId ?? string.Empty))
            {
                error = DuplicateKeyIdError(named);
                return false;
            }

            imported.Add(secret);
        }

        secrets = imported;
        return true;
    }

    /// <inheritdoc />
    public bool TryImportPublishedKeySet(
        JsonElement keySet,
        DateTimeOffset createdWhen,
        [NotNullWhen(true)] out IReadOnlyList<PersistedSecret>? secrets,
        [NotNullWhen(false)] out string? error
    )
    {
        secrets = null;
        if (!TryGetKeys(keySet, out var keys, out error))
            return false;

        var imported = new List<PersistedSecret>();
        var keyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in keys.EnumerateArray())
        {
            // A published private key is compromised, and a set that publishes one is not used at all.
            if (TryFindPrivateKeyMaterial(element, out error))
                return false;

            // RFC 7517 §5: a member that is not a key is ignored.
            if (!TryGetKey(element, out var key, out var projection))
                continue;

            if (!TryImportSetKey(key, projection, createdWhen, out var secret, out var keyError))
            {
                Logger.ClientJwksKeyIgnored(key.KeyType, key.KeyId, keyError);
                continue;
            }

            if (!keyIds.Add(key.KeyId ?? string.Empty))
            {
                error = DuplicateKeyIdError(key);
                return false;
            }

            imported.Add(secret);
        }

        secrets = imported;
        return true;
    }

    /// <inheritdoc />
    public bool TryImportKey(
        SecretKeyImportRequest request,
        [NotNullWhen(true)] out PersistedSecret? secret,
        [NotNullWhen(false)] out string? error
    )
    {
        secret = null;
        if (!SecretKeyTypeCatalog.TryGet(request.SecretType, out var descriptor))
        {
            error = $"The secret type '{request.SecretType}' is not supported.";
            return false;
        }

        if (request.Format != SecretImportFormats.Jwk)
            return TryImport(
                request,
                descriptor,
                projection: null,
                operationsUse: null,
                out secret,
                out error
            );

        if (!TryParseElement(request.KeyMaterial, out var element))
        {
            error = "The key material is not a JSON Web Key: a JSON object with a 'kty' member.";
            return false;
        }

        if (TryFindPrivateKeyMaterial(element, out error))
            return false;

        if (!TryGetKey(element, out var key, out var projection))
        {
            error = "The key material is not a JSON Web Key: a JSON object with a 'kty' member.";
            return false;
        }

        // The projection the key's 'kty' names reads the key, so it must serve the requested secret type.
        if (
            projection is null
            || !string.Equals(projection.KeyType, request.SecretType, StringComparison.Ordinal)
        )
        {
            error =
                $"The JSON Web Key's 'kty' value '{key.KeyType}' does not name a '{request.SecretType}' key.";
            return false;
        }

        if (
            !TryValidateKeyMembers(key, out var operationsUse, out error)
            || !TryMerge(
                JsonWebKeyParameterNames.KeyId,
                request.KeyId,
                key,
                out var keyId,
                out error
            )
            || !TryMerge(
                JsonWebKeyParameterNames.PublicKeyUse,
                request.Use,
                key,
                out var use,
                out error
            )
            || !TryMerge(
                JsonWebKeyParameterNames.Algorithm,
                request.Algorithm,
                key,
                out var algorithm,
                out error
            )
        )
        {
            return false;
        }

        var merged = new SecretKeyImportRequest
        {
            SecretId = request.SecretId,
            KeyId = keyId,
            SecretType = request.SecretType,
            Format = request.Format,
            KeyMaterial = request.KeyMaterial,
            Use = use,
            Algorithm = algorithm,
            CreatedWhen = request.CreatedWhen,
            ActivatesWhen = request.ActivatesWhen,
            RetiresWhen = request.RetiresWhen,
            ExpiresWhen = request.ExpiresWhen,
        };

        return TryImport(merged, descriptor, projection, operationsUse, out secret, out error);
    }

    private static bool TryGetKeys(
        JsonElement keySet,
        out JsonElement keys,
        [NotNullWhen(false)] out string? error
    )
    {
        // RFC 7517 §5: a JSON Web Key Set is an object whose 'keys' member is an array of keys.
        if (
            keySet.ValueKind == JsonValueKind.Object
            && keySet.TryGetProperty(JsonWebKeySetParameterNames.Keys, out keys)
            && keys.ValueKind == JsonValueKind.Array
        )
        {
            error = null;
            return true;
        }

        keys = default;
        error = "The JSON Web Key Set must be a JSON object with a 'keys' array.";
        return false;
    }

    /// <summary>
    /// Builds a key of a JSON Web Key Set under the rules of the registered key type its <c>kty</c> names and reports
    /// that key type's projection, or <c>null</c> for a <c>kty</c> no key type registers. A member that is not a JSON
    /// object, or whose <c>kty</c> is missing, not a string or empty, is not a key. The caller screens the member for
    /// private material first.
    /// </summary>
    // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
    private bool TryGetKey(
        JsonElement element,
        [NotNullWhen(true)] out JsonWebKey? key,
        out IJsonWebKeyProjection? projection
    )
    {
        if (element.ValueKind == JsonValueKind.Object)
            return JsonWebKeyProjectionCatalog.TryCreateJsonWebKey(
                element,
                out key,
                out projection
            );

        key = null;
        projection = null;
        return false;
    }

    /// <summary>
    /// Names a key of a registered set that declares no <c>kid</c> (absent, JSON <c>null</c> or empty) by its RFC 7638
    /// thumbprint, which any holder of the key computes. A key that declares a <c>kid</c>, a <c>kid</c> of another JSON
    /// type, or a <c>kty</c> the server has no rules for is returned unchanged, so the import reports it.
    /// </summary>
    private static bool TryNameKey(
        JsonWebKey key,
        [NotNullWhen(true)] out JsonWebKey? named,
        [NotNullWhen(false)] out string? error
    )
    {
        named = key;
        error = null;

        if (key.KeyTypeDescriptor is null || DeclaresKeyId(key))
            return true;

        if (!TryComputeThumbprint(key, out var thumbprint, out error))
        {
            named = null;
            return false;
        }

        named = key.WithKeyId(thumbprint);
        return true;
    }

    /// <summary>
    /// Gets a value indicating whether the key declares a usable <c>kid</c>: a non-empty string, or a value of another
    /// JSON type that the member validation reports. An absent member, JSON <c>null</c> and an empty string declare none.
    /// </summary>
    private static bool DeclaresKeyId(JsonWebKey key)
    {
        var element = key.AsElement();
        if (element.TryGetPropertyValue<string>(JsonWebKeyParameterNames.KeyId, out var kid))
            return kid.Length > 0;

        return element.TryGetPropertyValue<JsonElement>(JsonWebKeyParameterNames.KeyId, out var raw)
            && !raw.IsNullOrUndefined();
    }

    private static bool TryComputeThumbprint(
        JsonWebKey key,
        [NotNullWhen(true)] out string? thumbprint,
        [NotNullWhen(false)] out string? error
    )
    {
        try
        {
            thumbprint = key.ComputeThumbprint();
            error = null;
            return true;
        }
        catch (Exception exception)
            when (exception is InvalidOperationException or ArgumentException)
        {
            thumbprint = null;
            error = $"The key could not be named: {exception.Message}";
            return false;
        }
    }

    private static bool TryParseElement(string keyMaterial, out JsonElement element)
    {
        try
        {
            element = JsonElement.Parse(keyMaterial);
            return true;
        }
        catch (JsonException)
        {
            element = default;
            return false;
        }
    }

    /// <summary>
    /// Finds a private or secret member in the JSON Web Key before a <see cref="JsonWebKey"/> is built, because a
    /// <see cref="JsonWebKey"/> refuses one. An element that is not an object is not a key and has none to find.
    /// </summary>
    // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
    private bool TryFindPrivateKeyMaterial(
        JsonElement element,
        [NotNullWhen(true)] out string? error
    )
    {
        error = null;
        if (
            element.ValueKind != JsonValueKind.Object
            || !JsonWebKeyProjectionCatalog.ContainsPrivateKeyMaterial(element)
        )
        {
            return false;
        }

        element.TryGetPropertyValue<string>(JsonWebKeyParameterNames.KeyId, out var kid);
        element.TryGetPropertyValue<string>(JsonWebKeyParameterNames.KeyType, out var kty);
        error = PrivateKeyMaterialError(kid, kty);
        return true;
    }

    /// <summary>
    /// Imports one key of a JSON Web Key Set: a key of a registered type that carries a <c>kid</c> and consistent
    /// metadata, identified by that <c>kid</c> under a newly generated secret identifier. The key is imported through
    /// the projection the builder reported and the descriptor of its key type, and a key without both names an
    /// unregistered <c>kty</c> and is refused.
    /// </summary>
    private bool TryImportSetKey(
        JsonWebKey key,
        IJsonWebKeyProjection? projection,
        DateTimeOffset createdWhen,
        [NotNullWhen(true)] out PersistedSecret? secret,
        [NotNullWhen(false)] out string? error
    )
    {
        secret = null;

        if (
            projection is null
            || !SecretKeyTypeCatalog.TryGet(projection.KeyType, out var descriptor)
        )
        {
            error = $"The key type '{key.KeyType}' is not supported.";
            return false;
        }

        // Keys are selected by 'kid'. A registered set names an unnamed key by its thumbprint before this point, and a
        // published set ignores a key without one.
        if (string.IsNullOrEmpty(key.KeyId))
        {
            error = "Every key in the JSON Web Key Set must have a 'kid'.";
            return false;
        }

        if (!TryValidateKeyMembers(key, out var operationsUse, out error))
            return false;

        var request = new SecretKeyImportRequest
        {
            SecretId = CryptoService.GenerateResourceId(),
            KeyId = key.KeyId,
            SecretType = descriptor.KeyType,
            Format = SecretImportFormats.Jwk,
            KeyMaterial = key.ToJsonString(),
            Use = key.PublicKeyUse,
            Algorithm = key.Algorithm,
            CreatedWhen = createdWhen,
            ExpiresWhen = DateTimeOffset.MaxValue,
        };

        return TryImport(request, descriptor, projection, operationsUse, out secret, out error);
    }

    /// <summary>
    /// Validates the metadata members a key declares about itself: <c>kid</c>, <c>use</c>, and <c>alg</c> are strings,
    /// <c>use</c> is <c>sig</c> or <c>enc</c>, and <c>key_ops</c> is an array of distinct strings whose known operations
    /// all belong to one use, which agrees with <c>use</c> when both are present (RFC 7517 §4.3).
    /// </summary>
    private static bool TryValidateKeyMembers(
        JsonWebKey key,
        out string? operationsUse,
        [NotNullWhen(false)] out string? error
    )
    {
        operationsUse = null;
        var element = key.AsElement();

        string[] stringMembers =
        [
            JsonWebKeyParameterNames.KeyId,
            JsonWebKeyParameterNames.PublicKeyUse,
            JsonWebKeyParameterNames.Algorithm,
        ];
        foreach (var name in stringMembers)
        {
            if (
                element.TryGetProperty(name, out var member)
                && member.ValueKind != JsonValueKind.String
            )
            {
                error = $"The key's '{name}' member must be a string.";
                return false;
            }
        }

        var use = key.PublicKeyUse;
        if (use is not null && use is not (SecretKeyUses.Signature or SecretKeyUses.Encryption))
        {
            error =
                $"The key's 'use' value '{use}' is not supported; expected '{SecretKeyUses.Signature}' or "
                + $"'{SecretKeyUses.Encryption}'.";
            return false;
        }

        if (!element.TryGetProperty(JsonWebKeyParameterNames.KeyOperations, out var keyOperations))
        {
            error = null;
            return true;
        }

        if (
            keyOperations.ValueKind != JsonValueKind.Array
            || keyOperations
                .EnumerateArray()
                .Any(operation => operation.ValueKind != JsonValueKind.String)
        )
        {
            error = "The key's 'key_ops' member must be an array of strings.";
            return false;
        }

        var operations = key.KeyOperations ?? [];
        if (operations.Distinct(StringComparer.Ordinal).Count() != operations.Count)
        {
            error = "The key's 'key_ops' member must not repeat an operation.";
            return false;
        }

        var usesSignature = operations.Any(SignatureOperations.Contains);
        var usesEncryption = operations.Any(EncryptionOperations.Contains);
        if (usesSignature && usesEncryption)
        {
            error =
                "The key's 'key_ops' member must not combine signature and encryption operations.";
            return false;
        }

        operationsUse =
            usesSignature ? SecretKeyUses.Signature
            : usesEncryption ? SecretKeyUses.Encryption
            : null;

        if (use is not null && operationsUse is not null && use != operationsUse)
        {
            error = $"The key's 'key_ops' member is inconsistent with its 'use' value '{use}'.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryMerge(
        string memberName,
        string? requested,
        JsonWebKey key,
        out string? value,
        [NotNullWhen(false)] out string? error
    )
    {
        var declared = key.GetMember(memberName);
        if (
            requested is not null
            && declared is not null
            && !string.Equals(requested, declared, StringComparison.Ordinal)
        )
        {
            value = null;
            error =
                $"The requested '{memberName}' value '{requested}' contradicts the key's declared value '{declared}'.";
            return false;
        }

        value = requested ?? declared;
        error = null;
        return true;
    }

    /// <summary>
    /// Imports a public key through its descriptor and checks that the algorithm it declares, if any, agrees with its
    /// use and accepts the key's type and size. A request in the <c>jwk</c> format is read by the projection its key's
    /// <c>kty</c> names.
    /// </summary>
    private bool TryImport(
        SecretKeyImportRequest request,
        ISecretKeyTypeDescriptor descriptor,
        IJsonWebKeyProjection? projection,
        string? operationsUse,
        [NotNullWhen(true)] out PersistedSecret? secret,
        [NotNullWhen(false)] out string? error
    )
    {
        secret = null;

        if (descriptor.PublicKeyImportFormats.Count == 0)
        {
            error =
                $"A '{descriptor.KeyType}' key is secret key material and cannot be imported as a public key.";
            return false;
        }

        var importFormats = GetImportFormats(descriptor);
        if (!importFormats.Contains(request.Format))
        {
            var supportedFormats = importFormats.Select(format => $"'{format}'");
            error =
                $"The import format '{request.Format}' is not supported for a '{descriptor.KeyType}' key; expected "
                + string.Join(", ", supportedFormats)
                + ".";
            return false;
        }

        if (request.KeyId is { Length: > SecretMaxLengths.KeyId })
        {
            error = $"The key's 'kid' must not exceed {SecretMaxLengths.KeyId} characters.";
            return false;
        }

        var use = request.Use;
        if (use is not null && use is not (SecretKeyUses.Signature or SecretKeyUses.Encryption))
        {
            error =
                $"The use '{use}' is not supported; expected '{SecretKeyUses.Signature}' or "
                + $"'{SecretKeyUses.Encryption}'.";
            return false;
        }

        if (use is not null && operationsUse is not null && use != operationsUse)
        {
            error = $"The key's 'key_ops' member is inconsistent with the use '{use}'.";
            return false;
        }

        PersistedSecret imported;
        try
        {
            var descriptorRequest = ToDescriptorFormat(request, projection);
            imported = SecretImporter.ImportSecret(descriptorRequest);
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
            error = $"The key is invalid: {exception.Message}";
            return false;
        }

        if (request.Algorithm is { } algorithm)
        {
            // The imported key itself is checked, because its type and size alone do not show its curve, and a key on a
            // curve the algorithm does not accept, such as an Ed25519 key declared for ECDH-ES or a P-256 key declared
            // for ES256K, must not be registered.
            // See NCodeGroup/Jose ADR-1389: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md
            if (
                !SecretSerializer.TryDeserializePublicSecret(
                    imported,
                    out var publicKey,
                    out var readError
                )
            )
            {
                error = $"The key is invalid: {readError}";
                return false;
            }

            var declaration = new KeyAlgorithmDeclaration
            {
                Key = publicKey,
                Use = use ?? operationsUse,
                Algorithm = algorithm,
            };
            error = AlgorithmCollectionProvider.Collection.ValidateKeyAlgorithm(declaration);
            if (error is not null)
                return false;
        }

        secret = imported;
        error = null;
        return true;
    }

    /// <summary>
    /// Gets the formats a key of the descriptor's type imports, which lead with <c>jwk</c> when a JSON Web Key
    /// projection is registered for the type.
    /// </summary>
    private IReadOnlyCollection<string> GetImportFormats(ISecretKeyTypeDescriptor descriptor) =>
        JsonWebKeyProjectionCatalog.TryGet(descriptor.KeyType, out _)
            ? [SecretImportFormats.Jwk, .. descriptor.PublicKeyImportFormats]
            : descriptor.PublicKeyImportFormats;

    /// <summary>
    /// Converts a request whose key material is a JSON Web Key into the format its key type's descriptor imports, by
    /// reading the key through the projection its <c>kty</c> names. A request in another format, or with no projection,
    /// is returned as it is.
    /// </summary>
    // See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
    private static SecretKeyImportRequest ToDescriptorFormat(
        SecretKeyImportRequest request,
        IJsonWebKeyProjection? projection
    )
    {
        if (request.Format != SecretImportFormats.Jwk || projection is null)
            return request;

        var element = JsonElement.Parse(request.KeyMaterial);
        var parameters = projection.ReadPublicKey(element);
        return new SecretKeyImportRequest
        {
            SecretId = request.SecretId,
            KeyId = request.KeyId,
            SecretType = request.SecretType,
            Format = parameters.Format,
            KeyMaterial = parameters.KeyMaterial,
            Use = request.Use,
            Algorithm = request.Algorithm,
            CreatedWhen = request.CreatedWhen,
            ActivatesWhen = request.ActivatesWhen,
            RetiresWhen = request.RetiresWhen,
            ExpiresWhen = request.ExpiresWhen,
        };
    }

    private static string PrivateKeyMaterialError(string? keyId, string? keyType) =>
        (keyId ?? keyType) is { } name
            ? $"The key '{name}' carries private or symmetric key material; only public keys may be "
                + "registered."
            : "A key carries private or symmetric key material; only public keys may be registered.";

    private static string DuplicateKeyIdError(JsonWebKey key) =>
        $"The 'kid' value '{key.KeyId}' is not unique within the JSON Web Key Set.";
}
