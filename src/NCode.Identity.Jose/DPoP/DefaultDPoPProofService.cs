// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NCode.Buffers;
using NCode.Identity.Jose.Algorithms;
using NCode.Identity.Jose.Exceptions;
using NCode.Identity.Json;
using NCode.Identity.Jwk;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.KeyTypes;

namespace NCode.Identity.Jose.DPoP;

/// <summary>
/// Provides the default implementation of the <see cref="IDPoPProofService"/> abstraction (RFC 9449 §4). The proof's
/// embedded public <c>jwk</c> is imported through the registered secret key types and its signature is verified by the
/// registered JOSE signature algorithms, so every asymmetric key type and algorithm the JOSE stack supports is
/// available to DPoP without a parallel cryptographic code path.
/// </summary>
internal class DefaultDPoPProofService(
    TimeProvider timeProvider,
    IJoseSerializer joseSerializer,
    IAlgorithmCollectionProvider algorithmCollectionProvider,
    ISecretKeyTypeCatalog secretKeyTypeCatalog
) : IDPoPProofService
{
    private const int JtiSizeBytes = 16;
    private const int JwsSegmentCount = 3;

    private TimeProvider TimeProvider { get; } = timeProvider;
    private IJoseSerializer JoseSerializer { get; } = joseSerializer;
    private IAlgorithmCollectionProvider AlgorithmCollectionProvider { get; } =
        algorithmCollectionProvider;
    private ISecretKeyTypeCatalog SecretKeyTypeCatalog { get; } = secretKeyTypeCatalog;

    /// <inheritdoc />
    public async ValueTask<string> CreateProofAsync(
        DPoPProofCreationOptions options,
        CancellationToken cancellationToken
    )
    {
        var signingCredentials = options.SigningCredentials;
        var secretKey = signingCredentials.SecretKey;
        if (secretKey is not AsymmetricSecretKey)
        {
            throw new ArgumentException(
                "A DPoP proof must be signed with an asymmetric key.",
                nameof(options)
            );
        }

        if (
            !SecretKeyTypeCatalog.TryGet(secretKey.KeyType, out var descriptor)
            || descriptor.ExportPublicKey(secretKey) is not { } exportedPublicKey
        )
        {
            throw new ArgumentException(
                "The DPoP signing key's public key cannot be exported as a JSON Web Key.",
                nameof(options)
            );
        }

        if (!TryGetRequestUri(options.HttpUri, out var htu))
        {
            throw new ArgumentException(
                "The DPoP proof's HTTP URI must be an absolute HTTP or HTTPS URI.",
                nameof(options)
            );
        }

        var payload = new Dictionary<string, object>
        {
            [JoseClaimNames.Payload.Htm] = options.HttpMethod,
            [JoseClaimNames.Payload.Htu] = htu,
            [JoseClaimNames.Payload.Jti] = CreateJti(),
            [JoseClaimNames.Payload.Iat] = TimeProvider.GetUtcNow().ToUnixTimeSeconds(),
        };

        if (!string.IsNullOrEmpty(options.AccessToken))
            payload[JoseClaimNames.Payload.Ath] = ComputeAccessTokenHash(options.AccessToken);

        if (!string.IsNullOrEmpty(options.Nonce))
            payload[JoseClaimNames.Payload.Nonce] = options.Nonce;

        // The proof carries its public key in the 'jwk' header instead of a 'kid' (RFC 9449 §4.2).
        var jwkElement = exportedPublicKey.Jwk.AsElement();
        var signature = new JoseSignatureOptions(signingCredentials)
        {
            TokenType = JoseTokenTypes.DPoPJwt,
            AddKeyIdHeader = false,
            ProtectedHeaders =
            [
                new KeyValuePair<string, object>(JoseClaimNames.Header.Jwk, jwkElement),
            ],
        };

        var signingOptions = new JoseSigningOptions(signature);
        var encoder = JoseSerializer.CreateEncoder(signingOptions);
        return await encoder.EncodeAsync(payload, cancellationToken);
    }

    /// <inheritdoc />
    public bool TryValidateProof(
        string proofJwt,
        DPoPProofValidationParameters parameters,
        [NotNullWhen(true)] out DPoPProof? proof,
        [NotNullWhen(false)] out string? error
    )
    {
        proof = null;

        // A DPoP proof is a compact JWS: header.payload.signature (RFC 9449 §4.2); the spare slot catches extra segments.
        var proofSpan = proofJwt.AsSpan();
        Span<Range> ranges = stackalloc Range[JwsSegmentCount + 1];
        var segmentCount = proofSpan.Split(ranges, '.');
        if (segmentCount != JwsSegmentCount)
        {
            error = "The DPoP proof is not a well-formed compact JWS.";
            return false;
        }

        var encodedHeader = proofSpan[ranges[0]];
        var encodedPayload = proofSpan[ranges[1]];
        var encodedSigningInput = proofSpan[..ranges[1].End];
        var encodedSignature = proofSpan[ranges[2]];

        if (
            !TryDecodeObject(encodedHeader, out var header)
            || !TryDecodeObject(encodedPayload, out var payload)
        )
        {
            error = "The DPoP proof header or payload could not be decoded.";
            return false;
        }

        // typ MUST be "dpop+jwt" (RFC 9449 §4.3).
        if (
            !header.TryGetPropertyValue<string>(JoseClaimNames.Header.Typ, out var typ)
            || !string.Equals(typ, JoseTokenTypes.DPoPJwt, StringComparison.Ordinal)
        )
        {
            error = "The DPoP proof 'typ' header must be 'dpop+jwt'.";
            return false;
        }

        // No JWS extension is understood here, so a proof that marks any header as critical is rejected (RFC 7515
        // §4.1.11).
        if (header.TryGetProperty(JoseClaimNames.Header.Crit, out _))
        {
            error = "The DPoP proof 'crit' header is not supported.";
            return false;
        }

        // alg MUST be an asymmetric signature algorithm the caller accepts; never 'none' or a MAC (RFC 9449 §4.3).
        if (
            !header.TryGetPropertyValue<string>(JoseClaimNames.Header.Alg, out var alg)
            || string.IsNullOrEmpty(alg)
        )
        {
            error = "The DPoP proof is missing the 'alg' header.";
            return false;
        }

        if (
            !parameters.AllowedAlgorithms.Contains(alg, StringComparer.Ordinal)
            || !AlgorithmCollectionProvider.Collection.TryGetSignatureAlgorithm(
                alg,
                out var signatureAlgorithm
            )
            || !signatureAlgorithm.AcceptsOnly<AsymmetricSecretKey>()
        )
        {
            error = $"The DPoP proof 'alg' header '{alg}' is not supported.";
            return false;
        }

        if (!TryImportPublicKey(header, out var jwk, out var secretKey, out error))
            return false;

        var secretKeyType = secretKey.GetType();
        if (!signatureAlgorithm.TryGetKeyType(secretKeyType, out _))
        {
            error = $"The DPoP proof 'alg' header '{alg}' does not match the 'jwk' key type.";
            return false;
        }

        if (!signatureAlgorithm.IsKeyCompatible(secretKey))
        {
            error =
                $"The DPoP proof 'jwk' key size or curve is not supported by the '{alg}' algorithm.";
            return false;
        }

        if (
            !TryVerifySignature(
                signatureAlgorithm,
                secretKey,
                encodedSigningInput,
                encodedSignature,
                out error
            )
        )
            return false;

        // RFC 7638: the thumbprint is computed over the key type's required members in canonical form.
        string jwkThumbprint;
        try
        {
            jwkThumbprint = jwk.ComputeThumbprint();
        }
        catch (Exception exception)
            when (exception is NotSupportedException or InvalidOperationException)
        {
            error = "The DPoP proof 'jwk' is missing members required to compute its thumbprint.";
            return false;
        }

        if (!TryValidateClaims(payload, parameters, out var jti, out var issuedAt, out error))
            return false;

        payload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Nonce, out var nonce);

        proof = new DPoPProof
        {
            Algorithm = alg,
            PublicKey = jwk,
            JwkThumbprint = jwkThumbprint,
            Jti = jti,
            IssuedAt = issuedAt,
            Nonce = string.IsNullOrEmpty(nonce) ? null : nonce,
        };
        return true;
    }

    private bool TryImportPublicKey(
        JsonElement header,
        [NotNullWhen(true)] out JsonWebKey? jwk,
        [NotNullWhen(true)] out SecretKey? secretKey,
        [NotNullWhen(false)] out string? error
    )
    {
        jwk = null;
        secretKey = null;

        // The embedded public JWK is the key the proof is signed with and an access token is bound to; it MUST NOT
        // carry any private key material (RFC 9449 §4.3).
        if (
            !header.TryGetProperty(JoseClaimNames.Header.Jwk, out var jwkElement)
            || jwkElement.ValueKind != JsonValueKind.Object
        )
        {
            error = "The DPoP proof is missing the 'jwk' header.";
            return false;
        }

        try
        {
            jwk = new JsonWebKey(jwkElement);
        }
        catch (ArgumentException)
        {
            error = "The DPoP proof 'jwk' header is not a valid JSON Web Key.";
            return false;
        }

        if (
            !SecretKeyTypeCatalog.TryGetByJwkKeyType(jwk.KeyType, out var descriptor)
            || descriptor.JwkKeyType is not { } jwkKeyType
            || !descriptor.PublicKeyImportFormats.Contains(SecretKeyImportFormats.Jwk)
        )
        {
            error = $"The DPoP proof 'jwk' key type '{jwk.KeyType}' is not supported.";
            jwk = null;
            return false;
        }

        jwk = new JsonWebKey(jwkElement, jwkKeyType);

        // The key type's own private members count too, not only the standard private names.
        if (jwk.ContainsPrivateKeyMaterial)
        {
            error = "The DPoP proof 'jwk' header must not contain private key material.";
            jwk = null;
            return false;
        }

        try
        {
            using var keyMaterial = BufferFactory.CreateContiguousBufferWriter(isSensitive: false);
            IBufferWriter<byte> keyMaterialWriter = keyMaterial;
            var importParameters = new SecretKeyImportParameters
            {
                Format = SecretKeyImportFormats.Jwk,
                KeyMaterial = jwkElement.GetRawText(),
            };
            var imported = descriptor.ImportPublicKeyMaterial(
                importParameters,
                ref keyMaterialWriter
            );
            var keyMetadata = new KeyMetadata();
            secretKey = descriptor.DeserializeKeyMaterial(
                keyMetadata,
                imported.SecretEncoding,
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
            jwk = null;
            error = "The DPoP proof 'jwk' header is not a valid public key.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryVerifySignature(
        SignatureAlgorithm signatureAlgorithm,
        SecretKey secretKey,
        ReadOnlySpan<char> encodedSigningInput,
        ReadOnlySpan<char> encodedSignature,
        [NotNullWhen(false)] out string? error
    )
    {
        bool verified;
        try
        {
            using var signatureLease = Jose.JoseSerializer.DecodeBase64Url(
                encodedSignature,
                isSensitive: false,
                out var signature
            );
            using var signingInputLease = SecureEncoding.ASCII.RentBytes(
                encodedSigningInput,
                isSensitive: false,
                out Span<byte> signingInput
            );
            verified =
                signature.Length == signatureAlgorithm.GetSignatureSizeBytes(secretKey.KeySizeBits)
                && signatureAlgorithm.Verify(secretKey, signingInput, signature);
        }
        catch (Exception exception)
            when (exception is ArgumentException or JoseException or CryptographicException)
        {
            verified = false;
        }

        error = verified ? null : "The DPoP proof signature is invalid.";
        return verified;
    }

    private bool TryValidateClaims(
        JsonElement payload,
        DPoPProofValidationParameters parameters,
        [NotNullWhen(true)] out string? jti,
        out DateTimeOffset issuedAt,
        [NotNullWhen(false)] out string? error
    )
    {
        jti = null;
        issuedAt = default;

        // htm MUST equal the request method (RFC 9449 §4.3).
        if (
            !payload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Htm, out var htm)
            || !string.Equals(htm, parameters.HttpMethod, StringComparison.Ordinal)
        )
        {
            error = "The DPoP proof 'htm' claim does not match the request method.";
            return false;
        }

        // htu MUST equal the request URI with any query and fragment removed (RFC 9449 §4.3).
        if (
            !payload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Htu, out var htu)
            || !TryGetRequestUri(htu, out var proofUri)
            || !TryGetRequestUri(parameters.HttpUri, out var requestUri)
            || !string.Equals(proofUri, requestUri, StringComparison.Ordinal)
        )
        {
            error = "The DPoP proof 'htu' claim does not match the request URI.";
            return false;
        }

        // ath, when the proof accompanies an access token at a protected resource, MUST equal the base64url SHA-256
        // hash of that access token (RFC 9449 §4.3, §7.1).
        if (!string.IsNullOrEmpty(parameters.AccessToken))
        {
            var isAthValid = false;
            if (
                Ascii.IsValid(parameters.AccessToken)
                && payload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Ath, out var ath)
            )
            {
                var accessTokenHash = ComputeAccessTokenHash(parameters.AccessToken);
                isAthValid = string.Equals(ath, accessTokenHash, StringComparison.Ordinal);
            }

            if (!isAthValid)
            {
                error = "The DPoP proof 'ath' claim does not match the access token.";
                return false;
            }
        }

        // jti MUST be present so the caller can track the proof for replay (RFC 9449 §4.3, §11.1).
        if (
            !payload.TryGetPropertyValue<string>(JoseClaimNames.Payload.Jti, out jti)
            || string.IsNullOrEmpty(jti)
        )
        {
            jti = null;
            error = "The DPoP proof is missing the 'jti' claim.";
            return false;
        }

        // iat MUST be a valid NumericDate within the acceptable freshness window (RFC 9449 §4.3, §11.1).
        if (!payload.TryGetPropertyNumericDate(JoseClaimNames.Payload.Iat, out issuedAt))
        {
            jti = null;
            error = "The DPoP proof is missing a valid 'iat' claim.";
            return false;
        }

        var now = TimeProvider.GetUtcNow();
        if (issuedAt > now + parameters.Lifetime || issuedAt < now - parameters.Lifetime)
        {
            jti = null;
            error = "The DPoP proof 'iat' claim is outside the acceptable window.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Creates the <c>jti</c> of a proof.
    /// </summary>
    /// <returns>The base64url text, without padding, of <see cref="JtiSizeBytes"/> random bytes, which are not
    /// sensitive because the proof publishes them.</returns>
    private static string CreateJti()
    {
        using var owner = BufferFactory.RentRandom(
            JtiSizeBytes,
            isSensitive: false,
            out Span<byte> bytes
        );
        return BinaryTextEncoding.EncodeToString(bytes, BinaryTextFormat.Base64UrlStrict);
    }

    private static string ComputeAccessTokenHash(string accessToken)
    {
        var accessTokenBytes = SecureEncoding.ASCII.GetBytes(accessToken);
        var hash = SHA256.HashData(accessTokenBytes);
        return BinaryTextEncoding.EncodeToString(hash, BinaryTextFormat.Base64UrlStrict);
    }

    // Scheme, authority, and path, ignoring query and fragment (RFC 9449 §4.2, §4.3).
    private static bool TryGetRequestUri(string? value, [NotNullWhen(true)] out string? requestUri)
    {
        // On Unix a rooted path such as "/token" parses as an absolute file URI, so the scheme is checked too.
        if (
            !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        )
        {
            requestUri = null;
            return false;
        }

        requestUri = uri.GetLeftPart(UriPartial.Path);
        return true;
    }

    private static bool TryDecodeObject(ReadOnlySpan<char> encoded, out JsonElement element)
    {
        try
        {
            using var lease = Jose.JoseSerializer.DecodeBase64Url(
                encoded,
                isSensitive: false,
                out var utf8Json
            );
            element = JsonElement.Parse(utf8Json);
            return element.ValueKind == JsonValueKind.Object;
        }
        catch (Exception exception) when (exception is JoseException or JsonException)
        {
            element = default;
            return false;
        }
    }
}
