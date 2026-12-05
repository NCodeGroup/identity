// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Identity.Jose.SdJwt.Digests;
using NCode.Identity.Jose.SdJwt.Options;
using NCode.Identity.Jose.SdJwt.Processing;
using NCode.Identity.Jose.SdJwt.Verification;
using NCode.Identity.Json;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Time;
using NCode.Jose;
using NCode.Jose.Exceptions;

namespace NCode.Identity.Jose.SdJwt.Presentation;

/// <summary>
/// Provides the default implementation of <see cref="ISdJwtHolder"/>. The presentation is the issuer-signed JWT
/// followed by the chosen disclosures in the order the issuer gave them, and the Key Binding JWT is a compact
/// <c>kb+jwt</c> JWS over <c>iat</c>, <c>aud</c>, <c>nonce</c> and the <c>sd_hash</c> of everything before it,
/// computed with the SD-JWT's own <c>_sd_alg</c> (RFC 9901 §4.3).
/// </summary>
/// <param name="joseSerializer">The JOSE serializer that reads the issuer-signed JWT and signs the Key Binding JWT.</param>
/// <param name="digestAlgorithmCatalog">The registered hash algorithms.</param>
/// <param name="timeProvider">The clock that stamps the Key Binding JWT's <c>iat</c> claim.</param>
/// <param name="optionsAccessor">The accessor of the limits.</param>
// See ADR-1405.
internal class DefaultSdJwtHolder(
    IJoseSerializer joseSerializer,
    ISdJwtDigestAlgorithmCatalog digestAlgorithmCatalog,
    TimeProvider timeProvider,
    IOptions<SdJwtOptions> optionsAccessor
) : ISdJwtHolder
{
    private const int JwsPayloadSegment = 1;

    private IJoseSerializer JoseSerializer { get; } = joseSerializer;
    private ISdJwtDigestAlgorithmCatalog DigestAlgorithmCatalog { get; } = digestAlgorithmCatalog;
    private TimeProvider TimeProvider { get; } = timeProvider;
    private SdJwtOptions Options { get; } = optionsAccessor.Value;

    /// <inheritdoc />
    public SelectiveDisclosureJwt Parse(string serialized) =>
        SdJwtSerialization.Parse(serialized, Options.MaxDisclosureCount);

    /// <inheritdoc />
    public IReadOnlyList<DisclosedClaim> ResolveDisclosures(SelectiveDisclosureJwt sdJwt)
    {
        ArgumentNullException.ThrowIfNull(sdJwt);

        return Resolve(sdJwt).Processed.Disclosed;
    }

    /// <inheritdoc />
    public async ValueTask<string> CreatePresentationAsync(
        SdJwtPresentationOptions options,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(options);

        var sdJwt = options.SdJwt;
        var keyBinding = options.KeyBinding;
        if (keyBinding is not null)
        {
            if (keyBinding.SigningCredentials.SecretKey is not AsymmetricSecretKey)
                throw new ArgumentException(
                    "The Key Binding JWT must be signed with an asymmetric key.",
                    nameof(options)
                );

            if (string.IsNullOrEmpty(keyBinding.Audience))
                throw new ArgumentException(
                    "The Key Binding JWT's audience must not be empty.",
                    nameof(options)
                );

            if (string.IsNullOrEmpty(keyBinding.Nonce))
                throw new ArgumentException(
                    "The Key Binding JWT's nonce must not be empty.",
                    nameof(options)
                );
        }

        var (algorithm, processed) = Resolve(sdJwt);
        var parentsByDisclosure = new Dictionary<Disclosure, Disclosure?>(
            ReferenceEqualityComparer.Instance
        );
        foreach (var disclosed in processed.Disclosed)
            parentsByDisclosure[disclosed.Disclosure] = disclosed.Parent;

        var selected = new HashSet<Disclosure>(ReferenceEqualityComparer.Instance);
        foreach (var disclosure in options.Disclosures)
        {
            if (!parentsByDisclosure.ContainsKey(disclosure))
                throw new ArgumentException(
                    "A disclosure to reveal is not a disclosure of the SD-JWT.",
                    nameof(options)
                );

            // A nested disclosure is resolved only through the disclosure that carries its digest.
            for (var current = disclosure; current is not null && selected.Add(current); )
                current = parentsByDisclosure[current];
        }

        var presented = new List<Disclosure>(selected.Count);
        foreach (var disclosure in sdJwt.Disclosures)
        {
            if (selected.Contains(disclosure))
                presented.Add(disclosure);
        }

        var presentation = SdJwtSerialization.Serialize(
            sdJwt.IssuerSignedJwt,
            presented,
            keyBindingJwt: null
        );

        if (keyBinding is null)
            return presentation;

        return presentation
            + await CreateKeyBindingJwtAsync(
                keyBinding,
                algorithm,
                presentation,
                cancellationToken
            );
    }

    private async ValueTask<string> CreateKeyBindingJwtAsync(
        SdJwtKeyBindingOptions keyBinding,
        SdJwtDigestAlgorithm algorithm,
        string presentation,
        CancellationToken cancellationToken
    )
    {
        var payload = new Dictionary<string, object>
        {
            [JoseClaimNames.Payload.Iat] = TimeProvider
                .GetUtcNowWithPrecisionInSeconds()
                .ToUnixTimeSeconds(),
            [JoseClaimNames.Payload.Aud] = keyBinding.Audience,
            [JoseClaimNames.Payload.Nonce] = keyBinding.Nonce,
            [JoseClaimNames.Payload.SdHash] = algorithm.ComputeDigest(presentation),
        };

        var signature = new JoseSignatureOptions(keyBinding.SigningCredentials)
        {
            TokenType = JoseTokenTypes.KeyBindingJwt,
        };
        var signingOptions = new JoseSigningOptions(signature);
        var encoder = JoseSerializer.CreateEncoder(signingOptions);
        return await encoder.EncodeAsync(payload, cancellationToken);
    }

    private (SdJwtDigestAlgorithm Algorithm, ProcessedSdJwtPayload Processed) Resolve(
        SelectiveDisclosureJwt sdJwt
    )
    {
        var payload = ReadPayload(sdJwt.IssuerSignedJwt);
        var algorithm = DigestAlgorithmCatalog.Resolve(payload);
        var processor = new SdJwtPayloadProcessor(
            algorithm,
            Options.MaxNestingDepth,
            profile: null
        );
        return (algorithm, processor.Process(payload, sdJwt.Disclosures));
    }

    // The holder reads the payload it was issued without verifying the signature; verification is the verifier's.
    private JsonElement ReadPayload(string issuerSignedJwt)
    {
        CompactJwt compactJwt;
        try
        {
            compactJwt =
                JoseSerializer.Parse(issuerSignedJwt) as CompactJwt
                ?? throw new SdJwtException(
                    SdJwtVerificationFailureCodes.InvalidSdJwt,
                    "The issuer-signed JWT must be a compact JWS."
                );
        }
        catch (Exception exception) when (exception is JoseException or JsonException)
        {
            throw new SdJwtException(
                SdJwtVerificationFailureCodes.InvalidSdJwt,
                "The issuer-signed JWT is not a JOSE token in compact form.",
                exception
            );
        }

        if (
            compactJwt.ProtectionType != JoseProtectionTypes.Jws
            || compactJwt.Header.TryGetPropertyValue<bool>(JoseClaimNames.Header.B64, out var b64)
                && !b64
        )
            throw new SdJwtException(
                SdJwtVerificationFailureCodes.InvalidSdJwt,
                "The issuer-signed JWT must be a compact JWS with a base64url-encoded payload."
            );

        var encodedPayload = compactJwt.Segments[JwsPayloadSegment].Span;
        try
        {
            using var lease = BinaryTextEncoding.RentDecoded(
                encodedPayload,
                BinaryTextFormat.Base64UrlStrict,
                isSensitive: false,
                out Span<byte> utf8Json
            );

            var payload = JsonElement.Parse(utf8Json);
            if (payload.ValueKind != JsonValueKind.Object)
                throw new SdJwtException(
                    SdJwtVerificationFailureCodes.InvalidSdJwt,
                    "The issuer-signed JWT payload must be a JSON object."
                );

            return payload;
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            throw new SdJwtException(
                SdJwtVerificationFailureCodes.InvalidSdJwt,
                "The issuer-signed JWT payload must be a base64url-encoded JSON object.",
                exception
            );
        }
    }
}
