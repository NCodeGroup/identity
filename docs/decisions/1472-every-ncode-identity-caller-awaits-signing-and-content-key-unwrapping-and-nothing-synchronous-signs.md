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

Every NCode.Identity caller that signs a token or a DPoP proof, or unwraps the content key of a JWE sent to it, reaches
the signature or the unwrap through the product's asynchronous members, so a remote key makes each such caller wait on
the network, and the caller's cancellation has to reach the service.

NCode.Jose decides that signing and content-key unwrapping are asynchronous from the JOSE algorithm to every caller
([NCodeGroup/Jose ADR-1565](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1565-signing-and-content-key-unwrapping-are-asynchronous-from-the-jose-algorithm-to-every-caller.md)).

## Decision

**Every NCode.Identity caller of signing and content-key unwrapping awaits it, and nothing synchronous signs.**

1. **Every NCode.Identity caller awaits with a `CancellationToken`.** The protocol client's
   `DPoPProofKey.CreateProofAsync` returns a `ValueTask`, and every NCode.Identity caller of the product's signing,
   encoding and unwrapping members awaits them with its `CancellationToken`.

## Options considered

- **Blocking on the asynchronous call.** A synchronous method over `SignAsync` blocks a thread per call on the network,
  risks deadlock under a synchronization context, and is banned (`RS0030`).
- **Every NCode.Identity caller awaits with its `CancellationToken`.** Chosen: one path serves local and remote keys,
  and a remote call honors the caller's cancellation.

## Consequences

- A remote signature honors the caller's cancellation and bound.
- A method of NCode.Identity that signs or unwraps a content key is asynchronous and takes a `CancellationToken`.

## References

- [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md): the remote key
  that signs and decrypts through these seams.
- [NCodeGroup/Jose ADR-1282](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1282-the-jose-library-implements-neither-none-nor-rsa1-5-and-a-failed-jwe-decryption-reveals-no-cause.md): the random content key on a failed unwrap.
- [NCodeGroup/Jose ADR-1154](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md),
  [NCodeGroup/Jose ADR-1580](https://github.com/NCodeGroup/Jose/blob/v0.5.4/docs/decisions/1580-dpop-proofs-are-created-and-validated-by-one-jose-service-and-their-stateful-checks-stay-with-the-caller.md),
  [NCodeGroup/Jose ADR-1392](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md),
  [NCodeGroup/Jose ADR-1405](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md),
  [NCodeGroup/Jose ADR-1410](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1410-a-cwt-is-validated-fail-closed-and-its-claims-are-read-only-after-its-cose-layer-verifies.md):
  the decisions whose members are asynchronous.
- RFC 7516 section 11.5.
