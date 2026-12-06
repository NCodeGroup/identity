# 1472. Every NCode.Identity caller awaits signing and content-key unwrapping, and nothing synchronous signs

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

A signature or a content-key unwrap can be performed by a remote service
([ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md)): the private key is
in a key management service, and signing or decrypting is a network call that can wait, fail and be cancelled. A
primitive that fills a caller's span and returns cannot make that call without blocking its thread on a task, and
`RS0030` bans blocking on a task.

The encode path is span-based. `JoseSerializer` builds a JWS signing input from the encoded header and payload, and a
span cannot be held across an `await`. Every caller above it (the JWT encoder, DPoP proofs, SD-JWT issuance and
presentation, COSE signing and CWT issuance) reaches the signature algorithm through that path, so a signature that is
asynchronous at the bottom is asynchronous at every caller. The decode path is the mirror: a JWE decode reaches the key
management algorithm, and a remote decryption key makes the unwrap asynchronous at every decoder above it.

NCode.Jose decides that signing and content-key unwrapping are asynchronous from the JOSE algorithm to every caller
([NCodeGroup/Jose ADR-1565](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1565-signing-and-content-key-unwrapping-are-asynchronous-from-the-jose-algorithm-to-every-caller.md)).

## Decision

**Every NCode.Identity caller of signing and content-key unwrapping awaits it, and nothing synchronous signs.**

1. **Every NCode.Identity caller awaits with a `CancellationToken`.** The protocol client's
   `DPoPProofKey.CreateProofAsync` returns a `ValueTask`, and every NCode.Identity caller of the product's signing,
   encoding and unwrapping members awaits them with its `CancellationToken`.

## Options considered

- **Synchronous twins beside the asynchronous members.** A synchronous `Encode` would sign local keys and fail remote
  ones, and each caller would choose between two paths that behave differently by key. One asynchronous path serves
  every key.
- **Blocking on the asynchronous call.** A synchronous method over `SignAsync` blocks a thread per call on the network,
  risks deadlock under a synchronization context, and is banned (`RS0030`).
- **Signing before encoding.** Computing the signature ahead of the encoder keeps the encoder synchronous, but the
  signing input is the encoder's own output, so the caller would duplicate the header and payload encoding.
- **A signing callback on the credentials.** A delegate carried by the signing credentials moves the choice between
  local and remote signing into every credentials object and bypasses the algorithm's checks and its verification of the
  signature.
- **Verifying a remote decryption another way than the JWE tag.** The JWE's authentication tag authenticates every
  remote result, so a second check would add a service call and no assurance.
- **Asynchronous signing and unwrapping from the algorithm to every caller.** Chosen: one path serves local and remote
  keys.

## Consequences

- A remote signature honors the caller's cancellation and bound.
- A local key pays no allocation for the asynchronous seam, because `SignAsync` returns a completed `ValueTask` from
  `TrySign`.
- Each signature holds one pooled copy of its signing input across the `await`, returned to the pool when the signature
  is written.
- A caller that only authenticates or encrypts with COSE does not await.
- A well-addressed encrypted token costs at most one service call per decryption key.

## References

- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md): the remote key
  that signs and decrypts through these seams.
- [NCodeGroup/Jose ADR-1282](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1282-the-jose-library-implements-neither-none-nor-rsa1-5-and-a-failed-jwe-decryption-reveals-no-cause.md): the random content key on a failed unwrap.
- [NCodeGroup/Jose ADR-1154](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md),
  [ADR-1176](1176-dpop-proofs-are-created-and-validated-by-a-jose-service.md),
  [NCodeGroup/Jose ADR-1392](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md),
  [NCodeGroup/Jose ADR-1405](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md),
  [NCodeGroup/Jose ADR-1410](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1410-a-cwt-is-validated-fail-closed-and-its-claims-are-read-only-after-its-cose-layer-verifies.md): the
  decisions whose members are asynchronous.
- RFC 7516 section 11.5.
