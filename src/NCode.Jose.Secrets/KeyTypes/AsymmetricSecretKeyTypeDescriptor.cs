// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using JetBrains.Annotations;
using NCode.Buffers;
using NCode.Identity.Json;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Secrets.KeyTypes;

/// <summary>
/// Provides the common import and deserialization logic shared by the asymmetric (RSA / ECC) secret-key-type
/// descriptors: the <c>JWK</c> / <c>PEM</c> / certificate import dispatch (public-only), and the <c>PKCS#8</c> /
/// <c>SPKI</c> / <c>X.509</c> deserialization dispatch. Family-specific parsing is delegated to the abstract hooks a
/// concrete RSA or ECC descriptor implements. Applications can derive from this base to add support for custom
/// asymmetric key types.
/// </summary>
// See ADR-1104.
[PublicAPI]
public abstract class AsymmetricSecretKeyTypeDescriptor(ISecretKeyFactory secretKeyFactory)
    : SecretKeyTypeDescriptor
{
    /// <summary>
    /// Gets the factory used to build runtime <see cref="SecretKey"/> instances during deserialization.
    /// </summary>
    protected ISecretKeyFactory SecretKeyFactory { get; } = secretKeyFactory;

    /// <summary>
    /// Gets the <c>JWK</c> <c>kty</c> value this key type accepts (for example <c>RSA</c> or <c>EC</c>).
    /// </summary>
    public abstract override JsonWebKeyTypeDescriptor JwkKeyType { get; }

    /// <inheritdoc />
    public override IReadOnlyCollection<string> PublicKeyImportFormats { get; } =
    [SecretKeyImportFormats.Jwk, SecretKeyImportFormats.Pem, SecretKeyImportFormats.Certificate];

    /// <inheritdoc />
    public override ImportedSecretKeyMaterial ImportPublicKeyMaterial<TWriter>(
        SecretKeyImportParameters parameters,
        ref TWriter keyMaterial
    ) =>
        parameters.Format switch
        {
            SecretKeyImportFormats.Jwk => ImportJwk(parameters.KeyMaterial, ref keyMaterial),
            SecretKeyImportFormats.Pem => ImportPem(parameters.KeyMaterial, ref keyMaterial),
            SecretKeyImportFormats.Certificate => ImportCertificate(
                parameters.KeyMaterial,
                ref keyMaterial
            ),
            _ => throw new ArgumentException(
                $"The import format '{parameters.Format}' is not supported.",
                nameof(parameters)
            ),
        };

    /// <inheritdoc />
    public override SecretKey DeserializeKeyMaterial(
        KeyMetadata metadata,
        string secretEncoding,
        ReadOnlySpan<byte> keyMaterial
    ) =>
        secretEncoding switch
        {
            SecretEncodings.Pkcs8 => CreatePrivateKeyFromPkcs8(metadata, keyMaterial),
            SecretEncodings.Spki => CreatePublicKeyFromSpki(metadata, keyMaterial),
            SecretEncodings.X509 => DeserializeCertificate(metadata, keyMaterial),
            _ => throw new InvalidOperationException(
                $"The '{secretEncoding}' encoding is not supported for a '{KeyType}' secret."
            ),
        };

    /// <inheritdoc />
    public override ExportedPublicKey? ExportPublicKey(SecretKey secretKey)
    {
        if (secretKey is not AsymmetricSecretKey asymmetricSecretKey)
            return null;

        var jwk = WritePublicKeyJwk(asymmetricSecretKey);
        if (jwk is null)
            return null;

        var metadata = asymmetricSecretKey.Metadata;
        AddIfPresent(jwk, JsonWebKeyParameterNames.KeyId, metadata.KeyId);
        AddIfPresent(jwk, JsonWebKeyParameterNames.PublicKeyUse, metadata.Use);
        AddIfPresent(jwk, JsonWebKeyParameterNames.Algorithm, metadata.Algorithm);

        return new ExportedPublicKey
        {
            Jwk = new JsonWebKey(jwk, JwkKeyType),
            Pem = asymmetricSecretKey.ExportSubjectPublicKeyInfoPem(),
        };
    }

    private static void AddIfPresent(JsonObject jwk, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
            jwk[name] = value;
    }

    private ImportedSecretKeyMaterial ImportJwk<TWriter>(
        string keyMaterial,
        ref TWriter destination
    )
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        JsonElement root;
        try
        {
            root = JsonElement.Parse(keyMaterial);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException(
                "The supplied JWK material is not valid JSON.",
                nameof(keyMaterial),
                exception
            );
        }

        if (root.ValueKind != JsonValueKind.Object)
            throw new ArgumentException(
                "The supplied JWK material is not a JSON object.",
                nameof(keyMaterial)
            );

        root.TryGetPropertyValue<string>(JsonWebKeyParameterNames.KeyType, out var kty);
        if (!string.Equals(kty, JwkKeyType.Name, StringComparison.Ordinal))
            throw new ArgumentException(
                $"The JWK key type '{kty}' does not match the expected '{JwkKeyType.Name}' for a "
                    + $"'{KeyType}' secret.",
                nameof(keyMaterial)
            );

        // A JWK carrying any private or secret component is rejected: only public keys may be imported.
        var jwk = new JsonWebKey(root, JwkKeyType);
        if (jwk.ContainsPrivateKeyMaterial)
            throw new ArgumentException(
                "Importing private key material is not supported; supply a public JWK.",
                nameof(keyMaterial)
            );

        var (subjectPublicKeyInfo, keySizeBits) = ParseJwkPublicKey(root);
        if (!root.TryGetProperty(JsonWebKeyParameterNames.X509CertificateChain, out _))
            return Spki(subjectPublicKeyInfo, keySizeBits, ref destination);

        // The first 'x5c' certificate carries the key (RFC 7517 §4.7); keeping it lets a certificate the client
        // registered or published be matched by thumbprint (RFC 8705 §2.2). The rest of the chain is not needed.
        if (jwk.X509CertificateChain is not [var leaf, ..])
            throw new ArgumentException(
                "The JWK 'x5c' member must be a non-empty array of base64-encoded certificates.",
                nameof(keyMaterial)
            );

        var leafCertificateDer = DecodeJwkCertificate(leaf, subjectPublicKeyInfo);
        Write(leafCertificateDer, ref destination);
        return new ImportedSecretKeyMaterial
        {
            KeySizeBits = keySizeBits,
            SecretEncoding = SecretEncodings.X509,
        };
    }

    private static byte[] DecodeJwkCertificate(string value, byte[] subjectPublicKeyInfo)
    {
        X509Certificate2 certificate;
        try
        {
            using var derLease = BinaryTextEncoding.RentDecoded(
                value,
                BinaryTextFormat.Base64,
                isSensitive: false,
                out Span<byte> der
            );
            certificate = X509CertificateLoader.LoadCertificate(der);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            throw new ArgumentException(
                "The first certificate of the JWK 'x5c' member is malformed.",
                nameof(value),
                exception
            );
        }

        using (certificate)
        {
            var certificateKey = certificate.PublicKey.ExportSubjectPublicKeyInfo();
            if (!certificateKey.AsSpan().SequenceEqual(subjectPublicKeyInfo))
                throw new ArgumentException(
                    "The first certificate of the JWK 'x5c' member does not carry the JWK's public key.",
                    nameof(value)
                );

            return certificate.Export(X509ContentType.Cert);
        }
    }

    private ImportedSecretKeyMaterial ImportPem<TWriter>(
        string keyMaterial,
        ref TWriter destination
    )
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        if (!PemEncoding.TryFind(keyMaterial, out var fields))
            throw new ArgumentException(
                "The supplied PEM material is malformed.",
                nameof(keyMaterial)
            );

        var label = keyMaterial.AsSpan()[fields.Label];
        if (label.SequenceEqual("CERTIFICATE"))
            return ImportCertificate(keyMaterial, ref destination);

        if (!label.SequenceEqual("PUBLIC KEY"))
            throw new ArgumentException(
                $"Only 'PUBLIC KEY' or 'CERTIFICATE' PEM material may be imported; got '{label}'.",
                nameof(keyMaterial)
            );

        var (subjectPublicKeyInfo, keySizeBits) = ImportPublicKeyPem(keyMaterial);
        return Spki(subjectPublicKeyInfo, keySizeBits, ref destination);
    }

    private ImportedSecretKeyMaterial ImportCertificate<TWriter>(
        string keyMaterial,
        ref TWriter destination
    )
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        using var certificate = LoadCertificate(keyMaterial);
        if (!TryGetCertificateKeySizeBits(certificate, out var keySizeBits))
            throw new ArgumentException(
                $"The certificate's public key is not a '{KeyType}' key.",
                nameof(keyMaterial)
            );

        var certificateDer = certificate.Export(X509ContentType.Cert);
        Write(certificateDer, ref destination);
        return new ImportedSecretKeyMaterial
        {
            KeySizeBits = keySizeBits,
            SecretEncoding = SecretEncodings.X509,
        };
    }

    /// <summary>
    /// Writes the <c>SubjectPublicKeyInfo</c> bytes to the destination, advancing the writer, and describes the
    /// imported key material as <c>SPKI</c> with the specified key size.
    /// </summary>
    private static ImportedSecretKeyMaterial Spki<TWriter>(
        ReadOnlySpan<byte> subjectPublicKeyInfo,
        int keySizeBits,
        ref TWriter destination
    )
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        Write(subjectPublicKeyInfo, ref destination);
        return new ImportedSecretKeyMaterial
        {
            KeySizeBits = keySizeBits,
            SecretEncoding = SecretEncodings.Spki,
        };
    }

    /// <summary>
    /// Writes the source bytes to the destination and advances the writer by the number of bytes written.
    /// </summary>
    private static void Write<TWriter>(ReadOnlySpan<byte> source, ref TWriter destination)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        var span = destination.GetSpan(source.Length);
        source.CopyTo(span);
        destination.Advance(source.Length);
    }

    private AsymmetricSecretKey DeserializeCertificate(
        KeyMetadata metadata,
        ReadOnlySpan<byte> keyMaterial
    )
    {
        using var certificate = X509CertificateLoader.LoadCertificate(keyMaterial);
        return SecretKeyFactory.Create(metadata, certificate);
    }

    private static X509Certificate2 LoadCertificate(string keyMaterial)
    {
        try
        {
            if (keyMaterial.Contains("-----BEGIN", StringComparison.Ordinal))
                return X509Certificate2.CreateFromPem(keyMaterial);

            var trimmedKeyMaterial = keyMaterial.Trim();
            using var derLease = BinaryTextEncoding.RentDecoded(
                trimmedKeyMaterial,
                BinaryTextFormat.Base64,
                isSensitive: false,
                out Span<byte> der
            );
            return X509CertificateLoader.LoadCertificate(der);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            throw new ArgumentException(
                "The supplied certificate material is malformed.",
                nameof(keyMaterial),
                exception
            );
        }
    }

    /// <summary>
    /// Decodes a required base64url <c>JWK</c> member, throwing <see cref="ArgumentException"/> when it is absent or
    /// malformed.
    /// </summary>
    protected static byte[] GetRequiredBase64UrlMember(JsonElement root, string memberName)
    {
        if (!root.TryGetPropertyValue<string>(memberName, out var value))
            throw new ArgumentException($"The supplied JWK is missing the '{memberName}' member.");

        try
        {
            return BinaryTextEncoding.DecodeToArray(value, BinaryTextFormat.Base64UrlStrict);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException(
                $"The JWK '{memberName}' member is not valid base64url.",
                exception
            );
        }
    }

    /// <summary>
    /// Parses the family-specific public-key members of a validated <c>JWK</c> into <c>SubjectPublicKeyInfo</c> (SPKI)
    /// DER and the key size in bits.
    /// </summary>
    protected abstract (byte[] SubjectPublicKeyInfo, int KeySizeBits) ParseJwkPublicKey(
        JsonElement root
    );

    /// <summary>
    /// Imports a family-specific <c>PUBLIC KEY</c> PEM into <c>SubjectPublicKeyInfo</c> (SPKI) DER and the key size in
    /// bits.
    /// </summary>
    protected abstract (byte[] SubjectPublicKeyInfo, int KeySizeBits) ImportPublicKeyPem(
        string pem
    );

    /// <summary>
    /// Returns the key size in bits when the certificate's public key matches this descriptor's family; otherwise
    /// returns <c>false</c>.
    /// </summary>
    protected abstract bool TryGetCertificateKeySizeBits(
        X509Certificate2 certificate,
        out int keySizeBits
    );

    /// <summary>
    /// Builds the runtime <see cref="SecretKey"/> from a private <c>PKCS#8</c> key.
    /// </summary>
    protected abstract SecretKey CreatePrivateKeyFromPkcs8(
        KeyMetadata metadata,
        ReadOnlySpan<byte> pkcs8
    );

    /// <summary>
    /// Builds the runtime verify-only <see cref="SecretKey"/> from a public <c>SubjectPublicKeyInfo</c> (SPKI) key.
    /// </summary>
    protected abstract SecretKey CreatePublicKeyFromSpki(
        KeyMetadata metadata,
        ReadOnlySpan<byte> subjectPublicKeyInfo
    );

    /// <summary>
    /// Writes the family-specific public <c>JSON Web Key</c> members (<c>kty</c> plus the public key material) for the
    /// specified key, or returns <c>null</c> when the key cannot be represented (for example an unsupported elliptic
    /// curve). The common <c>kid</c>/<c>use</c>/<c>alg</c> members are added by the base.
    /// </summary>
    protected abstract JsonObject? WritePublicKeyJwk(AsymmetricSecretKey secretKey);
}
