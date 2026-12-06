// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.OpenId.Management.Contracts.Secrets;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.DataContracts;
using NCode.Jose.Secrets.KeyMaterial;
using NCode.Jose.Secrets.KeyTypes;

namespace NCode.Identity.OpenId.Management.Endpoints.Secrets;

/// <summary>
/// Provides the default implementation of <see cref="ISecretPublicKeyConverter"/>. It reads the secret's stored
/// public half through <see cref="ISecretSerializer.DeserializePublicSecret"/> and never unprotects private
/// material, then asks the key's <see cref="ISecretKeyTypeDescriptor"/> (the single extensibility seam) to export
/// it as a <c>JWK</c> and a <c>SubjectPublicKeyInfo</c> <c>PEM</c>. Secrets without exportable public material (for
/// example symmetric keys) yield <c>null</c>.
/// </summary>
// See ADR-1268.
// See NCodeGroup/Jose ADR-1560: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1560-a-key-type-is-one-registered-descriptor-in-one-catalog-and-stored-key-material-is-decoded-by-its-encoding.md
internal class DefaultSecretPublicKeyConverter(
    ISecretSerializer secretSerializer,
    ISecretKeyTypeCatalog secretKeyTypeCatalog
) : ISecretPublicKeyConverter
{
    private ISecretSerializer SecretSerializer { get; } = secretSerializer;

    private ISecretKeyTypeCatalog SecretKeyTypeCatalog { get; } = secretKeyTypeCatalog;

    /// <inheritdoc />
    // See ADR-1268.
    public PublicKeyResource? Convert(PersistedSecret secret)
    {
        if (
            !SecretKeyTypeCatalog.TryGet(secret.SecretType, out var descriptor)
            || !descriptor.SupportsPublicKeyExport
            || !secret.HasPublicKey()
        )
        {
            return null;
        }

        var secretKey = SecretSerializer.DeserializePublicSecret(secret);
        var exported = descriptor.ExportPublicKey(secretKey);
        return BuildResource(secret, exported);
    }

    private static PublicKeyResource? BuildResource(
        PersistedSecret secret,
        ExportedPublicKey? exported
    )
    {
        if (exported is null)
        {
            return null;
        }

        return new PublicKeyResource
        {
            SecretId = secret.SecretId,
            SecretType = secret.SecretType,
            Jwk = exported.Jwk.AsElement(),
            Pem = exported.Pem,
        };
    }
}
