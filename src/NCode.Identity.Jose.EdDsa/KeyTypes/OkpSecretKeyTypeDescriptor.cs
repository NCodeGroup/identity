// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using JetBrains.Annotations;
using Microsoft.AspNetCore.DataProtection;
using NCode.Buffers;
using NCode.Extensions.DataProtection;
using NCode.Identity.Jose.EdDsa.Keys;
using NCode.Identity.Json;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.KeyTypes;

namespace NCode.Identity.Jose.EdDsa.KeyTypes;

/// <summary>
/// The <see cref="ISecretKeyTypeDescriptor"/> for <c>OKP</c> (Octet Key Pair) keys (RFC 8037): the <c>EdDSA</c> signing
/// curves Ed25519 and Ed448 and the <c>ECDH-ES</c> key-agreement curves X25519 and X448. Generates private keys, imports
/// public <c>JWK</c>/<c>PEM</c> material, and deserializes stored <c>PKCS#8</c>/<c>SPKI</c> DER into
/// <see cref="OkpSecretKey"/> instances, data-protecting the private key in memory.
/// </summary>
/// <param name="dataProtectorFactory">
/// The <see cref="IDataProtectorFactory{T}"/> used to protect and unprotect private keys at rest in memory.
/// </param>
[PublicAPI]
public sealed class OkpSecretKeyTypeDescriptor(
    IDataProtectorFactory<SecretKey> dataProtectorFactory
) : ISecretKeyTypeDescriptor
{
    private IDataProtector DataProtector { get; } = dataProtectorFactory.CreateDataProtector();

    /// <inheritdoc />
    public string KeyType => OkpSecretKey.TypeName;

    /// <inheritdoc />
    public Type KeyClrType => typeof(OkpSecretKey);

    /// <inheritdoc />
    public JsonWebKeyTypeDescriptor JwkKeyType => JsonWebKeyTypeDescriptors.Okp;

    /// <inheritdoc />
    public bool IsAsymmetric => true;

    /// <inheritdoc />
    public bool SupportsPublicKeyExport => true;

    /// <inheritdoc />
    public IReadOnlyCollection<string> PublicKeyImportFormats { get; } =
    [SecretKeyImportFormats.Jwk, SecretKeyImportFormats.Pem];

    /// <inheritdoc />
    public string? ValidateGeneration(SecretKeyGenerationParameters parameters) =>
        TryResolveCurve(parameters, out _, out var error) ? null : error;

    /// <inheritdoc />
    public GeneratedSecretKeyMaterial GenerateKeyMaterial(
        SecretKeyGenerationParameters parameters,
        SecretKeyMaterialProtector protect
    )
    {
        if (!TryResolveCurve(parameters, out var curve, out var error))
        {
            throw new ArgumentException(error, nameof(parameters));
        }

        Span<byte> seed = stackalloc byte[curve.PrivateKeySize];
        RandomNumberGenerator.Fill(seed);
        var pkcs8 = OkpKeyEncoder.BuildPkcs8(curve, seed);
        try
        {
            Span<byte> publicKey = stackalloc byte[curve.PublicKeySize];
            curve.GeneratePublicKey(seed, publicKey);

            using var subjectPublicKeyInfoBuffer = BufferFactory.CreateContiguousBufferWriter(
                isSensitive: false
            );
            IBufferWriter<byte> subjectPublicKeyInfoWriter = subjectPublicKeyInfoBuffer;
            OkpKeyEncoder.WriteSubjectPublicKeyInfo(
                curve,
                publicKey,
                ref subjectPublicKeyInfoWriter
            );

            return new GeneratedSecretKeyMaterial
            {
                ProtectedKeyMaterial = protect(pkcs8),
                KeySizeBits = curve.KeySizeBits,
                SecretEncoding = SecretEncodings.Pkcs8,
                SecretMaterial = null,
                PublicKey = BinaryTextEncoding.EncodeToString(
                    subjectPublicKeyInfoBuffer.WrittenSpan,
                    BinaryTextFormat.Base64UrlStrict
                ),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(seed);
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    /// <inheritdoc />
    public ImportedSecretKeyMaterial ImportPublicKeyMaterial(
        SecretKeyImportParameters parameters,
        SecretKeyMaterialProtector protect
    )
    {
        var (curve, publicKey) = parameters.Format switch
        {
            SecretKeyImportFormats.Jwk => ParseJwkPublicKey(parameters.KeyMaterial),
            SecretKeyImportFormats.Pem => ParsePemPublicKey(parameters.KeyMaterial),
            _ => throw new ArgumentException(
                $"The import format '{parameters.Format}' is not supported for OKP keys.",
                nameof(parameters)
            ),
        };

        using var buffer = BufferFactory.CreateContiguousBufferWriter(isSensitive: false);
        IBufferWriter<byte> writer = buffer;
        OkpKeyEncoder.WriteSubjectPublicKeyInfo(curve, publicKey, ref writer);
        return new ImportedSecretKeyMaterial
        {
            ProtectedKeyMaterial = protect(buffer.WrittenSpan),
            KeySizeBits = curve.KeySizeBits,
            SecretEncoding = SecretEncodings.Spki,
        };
    }

    /// <inheritdoc />
    public SecretKey DeserializeKeyMaterial(
        KeyMetadata metadata,
        string secretEncoding,
        ReadOnlySpan<byte> keyMaterial
    )
    {
        switch (secretEncoding)
        {
            case SecretEncodings.Pkcs8:
            {
                if (
                    !OkpKeyEncoder.TryParsePkcs8(keyMaterial, out var curve, out var seed)
                    || curve is null
                    || seed is null
                )
                {
                    throw new InvalidOperationException(
                        "The stored OKP PKCS#8 material is malformed."
                    );
                }

                try
                {
                    var publicKey = new byte[curve.PublicKeySize];
                    curve.GeneratePublicKey(seed, publicKey);
                    var protectedSeed = ProtectSeed(seed);
                    return new DefaultOkpSecretKey(
                        DataProtector,
                        metadata,
                        curve,
                        protectedSeed,
                        publicKey
                    );
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(seed);
                }
            }

            case SecretEncodings.Spki:
            {
                if (
                    !OkpKeyEncoder.TryParseSubjectPublicKeyInfo(
                        keyMaterial,
                        out var curve,
                        out var publicKey
                    )
                    || curve is null
                    || publicKey is null
                )
                {
                    throw new InvalidOperationException(
                        "The stored OKP SPKI material is malformed."
                    );
                }

                return new PublicOkpSecretKey(metadata, curve, publicKey);
            }

            default:
                throw new InvalidOperationException(
                    $"The '{secretEncoding}' encoding is not supported for an OKP secret."
                );
        }
    }

    /// <inheritdoc />
    public ExportedPublicKey? ExportPublicKey(SecretKey secretKey)
    {
        if (
            secretKey is not OkpSecretKey okp
            || !OkpCurves.TryGetByName(okp.CurveName, out var curve)
        )
        {
            return null;
        }

        Span<byte> publicKey = stackalloc byte[curve.PublicKeySize];
        var writer = new FixedSpanBufferWriter<byte>(publicKey);
        okp.ExportPublicKey(ref writer);

        var jwk = new JsonObject
        {
            [JsonWebKeyParameterNames.KeyType] = JsonWebKeyTypeDescriptors.Okp.Name,
            [JsonWebKeyParameterNames.Curve] = okp.CurveName,
            [JsonWebKeyParameterNames.X] = BinaryTextEncoding.EncodeToString(
                publicKey,
                BinaryTextFormat.Base64UrlStrict
            ),
        };
        AddIfPresent(jwk, JsonWebKeyParameterNames.KeyId, okp.Metadata.KeyId);
        AddIfPresent(jwk, JsonWebKeyParameterNames.PublicKeyUse, okp.Metadata.Use);
        AddIfPresent(jwk, JsonWebKeyParameterNames.Algorithm, okp.Metadata.Algorithm);

        return new ExportedPublicKey
        {
            Jwk = new JsonWebKey(jwk, JsonWebKeyTypeDescriptors.Okp),
            Pem = okp.ExportSubjectPublicKeyInfoPem(),
        };
    }

    // Resolves the requested curve by name. A signing and an agreement curve can share a size, as Ed25519 and X25519
    // do, and the descriptor has no algorithm to tell them apart, so the size does not select a curve; a curve fixes
    // the size of its keys, so a named curve is refused for any other requested size.
    private static bool TryResolveCurve(
        SecretKeyGenerationParameters parameters,
        [NotNullWhen(true)] out OkpCurve? curve,
        [NotNullWhen(false)] out string? error
    )
    {
        if (parameters.Curve is null)
        {
            curve = null;
            error =
                $"An OKP key is generated on a named curve; expected {OkpCurves.SupportedNames}.";
            return false;
        }

        if (!OkpCurves.TryGetByName(parameters.Curve, out curve))
        {
            error =
                $"The OKP curve '{parameters.Curve}' is not supported; expected {OkpCurves.SupportedNames}.";
            return false;
        }

        if (curve.KeySizeBits != parameters.KeySizeBits)
        {
            error =
                $"The OKP key size '{parameters.KeySizeBits}' bits is invalid for the curve '{curve.Name}', whose "
                + $"keys are {curve.KeySizeBits} bits.";
            curve = null;
            return false;
        }

        error = null;
        return true;
    }

    private ReadOnlyMemory<byte> ProtectSeed(ReadOnlySpan<byte> seed)
    {
        var buffer = BufferFactory.CreateArrayBufferWriter();
        DataProtector.ProtectSpan(seed, ref buffer);
        return buffer.WrittenMemory;
    }

    private static (OkpCurve Curve, byte[] PublicKey) ParseJwkPublicKey(string keyMaterial)
    {
        JsonElement root;
        try
        {
            root = JsonElement.Parse(keyMaterial);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("The supplied JWK material is not valid JSON.", exception);
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("The supplied JWK material is not a JSON object.");
        }

        if (
            !root.TryGetPropertyValue<string>(JsonWebKeyParameterNames.KeyType, out var kty)
            || kty != JsonWebKeyTypeDescriptors.Okp.Name
        )
        {
            throw new ArgumentException("The supplied JWK is not an 'OKP' key.");
        }

        // A JWK carrying any private or secret component is rejected: only public keys may be imported.
        if (new JsonWebKey(root, JsonWebKeyTypeDescriptors.Okp).ContainsPrivateKeyMaterial)
        {
            throw new ArgumentException(
                "Importing private key material is not supported; supply a public JWK."
            );
        }

        if (
            !root.TryGetPropertyValue<string>(JsonWebKeyParameterNames.Curve, out var crv)
            || !OkpCurves.TryGetByName(crv, out var curve)
        )
        {
            throw new ArgumentException(
                "The supplied OKP JWK has an unsupported or missing 'crv'."
            );
        }

        if (!root.TryGetPropertyValue<string>(JsonWebKeyParameterNames.X, out var x))
        {
            throw new ArgumentException("The supplied OKP JWK is missing the 'x' member.");
        }

        byte[] publicKey;
        try
        {
            publicKey = BinaryTextEncoding.DecodeToArray(x, BinaryTextFormat.Base64UrlStrict);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException(
                "The OKP JWK 'x' member is not valid base64url.",
                exception
            );
        }

        if (publicKey.Length != curve.PublicKeySize)
        {
            throw new ArgumentException(
                $"The OKP JWK 'x' member has the wrong length for curve '{curve.Name}'."
            );
        }

        return (curve, publicKey);
    }

    private static (OkpCurve Curve, byte[] PublicKey) ParsePemPublicKey(string keyMaterial)
    {
        if (!PemEncoding.TryFind(keyMaterial, out var fields))
        {
            throw new ArgumentException("The supplied PEM material is malformed.");
        }

        var label = keyMaterial.AsSpan()[fields.Label];
        if (!label.SequenceEqual("PUBLIC KEY"))
        {
            throw new ArgumentException(
                $"Only 'PUBLIC KEY' PEM material may be imported for OKP keys; got '{label}'."
            );
        }

        var der = new byte[fields.DecodedDataLength];
        var base64Data = keyMaterial.AsSpan()[fields.Base64Data];
        if (
            !BinaryTextEncoding.IsValid(base64Data, BinaryTextFormat.Base64)
            || !BinaryTextEncoding.TryDecode(base64Data, BinaryTextFormat.Base64, der, out _)
        )
        {
            throw new ArgumentException("The supplied PEM material is not valid base64.");
        }

        if (
            !OkpKeyEncoder.TryParseSubjectPublicKeyInfo(der, out var curve, out var publicKey)
            || curve is null
            || publicKey is null
        )
        {
            throw new ArgumentException("The supplied PEM is not a supported OKP public key.");
        }

        return (curve, publicKey);
    }

    private static void AddIfPresent(JsonObject jwk, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            jwk[name] = value;
        }
    }
}
