// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.OpenId.Management.Contracts.Secrets;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Jose.JsonWebKeys;
using NCode.Jwk;
using NCode.Secrets.KeyMaterial;
using NCode.Secrets.KeyTypes;

namespace NCode.Identity.OpenId.Management.Endpoints.Secrets;

/// <summary>
/// Provides the default implementation of <see cref="ISecretPublicKeyConverter"/>. It reads the secret's stored public
/// half through <see cref="ISecretSerializer.DeserializePublicSecret"/> and never unprotects private material. The
/// key's <see cref="ISecretKeyTypeDescriptor"/> exports the <c>SubjectPublicKeyInfo</c> <c>PEM</c> and the key's
/// <see cref="IJsonWebKeyProjection"/> exports the <c>JWK</c>. Secrets without exportable public material (for example
/// symmetric keys) yield <c>null</c>.
/// </summary>
// See ADR-1268.
// See NCodeGroup/Jose ADR-1592: https://github.com/NCodeGroup/Jose/blob/v0.9.0/docs/decisions/1592-the-key-model-is-the-product-ncode-secrets-in-a-repository-of-its-own-and-a-keys-json-web-key-form-is-ncode-joses.md
internal class DefaultSecretPublicKeyConverter(
    ISecretSerializer secretSerializer,
    ISecretKeyTypeCatalog secretKeyTypeCatalog,
    IJsonWebKeyProjectionCatalog jsonWebKeyProjectionCatalog
) : ISecretPublicKeyConverter
{
    private ISecretSerializer SecretSerializer { get; } = secretSerializer;

    private ISecretKeyTypeCatalog SecretKeyTypeCatalog { get; } = secretKeyTypeCatalog;

    private IJsonWebKeyProjectionCatalog JsonWebKeyProjectionCatalog { get; } =
        jsonWebKeyProjectionCatalog;

    /// <inheritdoc />
    // See ADR-1268.
    public PublicKeyResource? Convert(PersistedSecret secret)
    {
        if (
            !SecretKeyTypeCatalog.TryGet(secret.SecretType, out var descriptor)
            || !descriptor.SupportsPublicKeyExport
            || !secret.HasPublicKey()
            || !JsonWebKeyProjectionCatalog.TryGet(secret.SecretType, out var projection)
        )
        {
            return null;
        }

        var secretKey = SecretSerializer.DeserializePublicSecret(secret);
        var exported = descriptor.ExportPublicKey(secretKey);
        var jwk = projection.ExportPublicKey(secretKey);
        return BuildResource(secret, exported, jwk);
    }

    private static PublicKeyResource? BuildResource(
        PersistedSecret secret,
        ExportedPublicKey? exported,
        JsonWebKey? jwk
    )
    {
        if (exported is null || jwk is null)
        {
            return null;
        }

        return new PublicKeyResource
        {
            SecretId = secret.SecretId,
            SecretType = secret.SecretType,
            Jwk = jwk.AsElement(),
            Pem = exported.Pem,
        };
    }
}
