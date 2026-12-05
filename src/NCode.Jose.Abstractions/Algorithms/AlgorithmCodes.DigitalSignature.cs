// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

namespace NCode.Jose.Algorithms;

public partial class AlgorithmCodes
{
    /// <summary>
    /// Contains constants of various supported cryptographic algorithms used for digital signatures.
    /// </summary>
    /// <remarks>
    /// References: https://datatracker.ietf.org/doc/html/rfc7518#section-3
    /// </remarks>
    public static class DigitalSignature
    {
        /// <summary>
        /// Specifies that a digital signature is not used.
        /// </summary>
        public const string None = "none";

        /// <summary>
        /// HMAC with SHA-256
        /// </summary>
        public const string HmacSha256 = "HS256";

        /// <summary>
        /// HMAC with SHA-384
        /// </summary>
        public const string HmacSha384 = "HS384";

        /// <summary>
        /// HMAC with SHA-512
        /// </summary>
        public const string HmacSha512 = "HS512";

        /// <summary>
        /// RSA Signature with SHA-256
        /// </summary>
        public const string RsaSha256 = "RS256";

        /// <summary>
        /// RSA Signature with SHA-384
        /// </summary>
        public const string RsaSha384 = "RS384";

        /// <summary>
        /// RSA Signature with SHA-512
        /// </summary>
        public const string RsaSha512 = "RS512";

        /// <summary>
        /// ECDSA using P-256 and SHA-256
        /// </summary>
        public const string EcdsaSha256 = "ES256";

        /// <summary>
        /// ECDSA using P-384 and SHA-384
        /// </summary>
        public const string EcdsaSha384 = "ES384";

        /// <summary>
        /// ECDSA using P-521 and SHA-512
        /// </summary>
        public const string EcdsaSha512 = "ES512";

        /// <summary>
        /// ECDSA using secp256k1 and SHA-256 (RFC 8812). Registered by an opt-in package where the platform supports
        /// the secp256k1 curve.
        /// </summary>
        public const string EcdsaSecp256k1Sha256 = "ES256K";

        /// <summary>
        /// RSASSA-PSS using SHA-256 and MGF1 with SHA-256
        /// </summary>
        public const string RsaSsaPssSha256 = "PS256";

        /// <summary>
        /// RSASSA-PSS using SHA-384 and MGF1 with SHA-384
        /// </summary>
        public const string RsaSsaPssSha384 = "PS384";

        /// <summary>
        /// RSASSA-PSS using SHA-512 and MGF1 with SHA-512
        /// </summary>
        public const string RsaSsaPssSha512 = "PS512";

        /// <summary>
        /// Edwards-curve Digital Signature Algorithm (EdDSA) — the JWA <c>alg</c> identifier for Ed25519 and Ed448 (RFC
        /// 8037). The concrete curve is selected from the signing key's OKP <c>crv</c>. Deprecated by RFC 9864 in
        /// favour of Ed25519 and Ed448; kept for interoperability.
        /// </summary>
        public const string EdDsa = "EdDSA";

        /// <summary>
        /// EdDSA using Ed25519, fully specified (RFC 9864)
        /// </summary>
        public const string Ed25519 = "Ed25519";

        /// <summary>
        /// EdDSA using Ed448, fully specified (RFC 9864)
        /// </summary>
        public const string Ed448 = "Ed448";

        /// <summary>
        /// Module-Lattice-Based Digital Signature Algorithm (ML-DSA) at parameter set 44 (FIPS 204 / RFC 9964).
        /// </summary>
        public const string MlDsa44 = "ML-DSA-44";

        /// <summary>
        /// Module-Lattice-Based Digital Signature Algorithm (ML-DSA) at parameter set 65 (FIPS 204 / RFC 9964).
        /// </summary>
        public const string MlDsa65 = "ML-DSA-65";

        /// <summary>
        /// Module-Lattice-Based Digital Signature Algorithm (ML-DSA) at parameter set 87 (FIPS 204 / RFC 9964).
        /// </summary>
        public const string MlDsa87 = "ML-DSA-87";
    }
}
