# NCode.Identity.Jwk

First-class **JSON Web Key** (JWK, RFC 7517), **JSON Web Key Set** (JWKS, RFC 7517 §5), and **JWK Thumbprint** /
**Thumbprint URI** (RFC 7638 / RFC 9278) types for the NCode.Identity family — a rich, serializable key model
(`JsonWebKey`, `JsonWebKeySet`) shared by the JOSE and Secrets libraries.

## Why there is no `NCode.Identity.Jwk.Abstractions` package

This is intentional, and it is the one place in the family where a type is deliberately **not** split into a contracts
package. The decision is
[ADR-1119](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1119-a-di-free-jwk-package-models-keys-sets-and-thumbprints-and-key-types-register-their-rules.md).
In short:

- **Our `*.Abstractions` packages hold contracts only — no logic.** That rule is what the whole Abstractions/impl split
  exists to enforce.
- **A JWK is a genuinely *used*, behavior-bearing type**, not a dumb DTO. It produces its typed members, computes the
  RFC 7638 canonical thumbprint, and is consumed to verify proofs and assemble a JWKS. That behavior must not live in an
  abstractions package — so a JWK type cannot simply be dropped into one.
- **A "dumb DTO" JWK is duct tape.** A logic-free `JsonWebKey` DTO (typed members + `[JsonExtensionData]`) in an
  abstractions package satisfies the no-logic rule on paper but leaves every real consumer hand-rolling `JsonObject` /
  `JsonElement` and converting only at the serialization edges: the type is bolted on, not used.
- **It must be first-class in *both* the Secrets and JOSE stacks.** `NCode.Jose.Secrets.Abstractions` is the lowest
  shared layer (`Jose.Abstractions` depends on it) and is where the descriptor seam that produces JWK members lives. So
  a single shared JWK type cannot live in `Jose.Abstractions` (Secrets could not see it), and putting a behavior-bearing
  type in `NCode.Jose.Secrets.Abstractions` would violate the no-logic rule.

The resolution is to ship the rich, behavior-bearing JWK model as **its own dedicated, logic-bearing library** —
neither an abstractions package nor folded into Secrets or JOSE. Consumers that need JWK depend on this package
directly; there is no contracts-only companion to depend on, by design.

## Contributing a key type

A `JsonWebKey` carries a `JsonWebKeyTypeDescriptor` that names its thumbprint members and its private members. The IANA
key types (`RSA`, `EC`, `OKP`, `oct` and `AKP`) are built in as `JsonWebKeyTypeDescriptors`. A contributed key type
returns its own descriptor from `ISecretKeyTypeDescriptor.JwkKeyType`, and code that resolved it constructs
`new JsonWebKey(element, descriptor)` so the key uses that type's rules. The standard private member names stay private
for every key type. See
[ADR-1119](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1119-a-di-free-jwk-package-models-keys-sets-and-thumbprints-and-key-types-register-their-rules.md).
A set read with `JsonWebKeySet.Parse(json, keyTypeDescriptors)` or `new JsonWebKeySet(element, keyTypeDescriptors)`
builds each key of a supplied type with its descriptor; pass the `JwkKeyType` of each
`ISecretKeyTypeCatalog.Descriptors` entry that has one (it is `null` for a key type with no JSON Web Key form, and a
`null` descriptor throws `ArgumentException`). A set deserialized through `System.Text.Json` uses the standard
descriptors only.

## Thumbprint URI hash names

`ComputeThumbprintUri(HashAlgorithmName)` names SHA-256, SHA-384, SHA-512, SHA3-256, SHA3-384 and SHA3-512 by their
names in the IANA [Named Information Hash Algorithm Registry](https://www.iana.org/assignments/named-information)
(`sha-256` … `sha3-512`), as RFC 9278 §4 requires. For another hash the framework computes, pass its registry name to
`ComputeThumbprintUri(HashAlgorithmName, string)`. A truncated hash name, such as `sha-256-128`, is never produced. See
[ADR-1119](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1119-a-di-free-jwk-package-models-keys-sets-and-thumbprints-and-key-types-register-their-rules.md).

## Registration

The package registers nothing: the key model is free of dependency injection, so any code constructs and reads a
`JsonWebKey` or a `JsonWebKeySet` directly. The key types a host contributes reach it through the descriptors that
`NCode.Jose.Secrets.Abstractions`' `ISecretKeyTypeCatalog` lists.

## Related Packages

- `NCode.Identity.Json` holds the JSON value model this package builds on.
- `NCode.Jose.Secrets.Abstractions` and `NCode.Identity.Jose.Abstractions` use the key model for secret keys and for
  JOSE headers and key sets.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1119](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1119-a-di-free-jwk-package-models-keys-sets-and-thumbprints-and-key-types-register-their-rules.md):
  a DI-free JWK package models keys, sets and thumbprints, and key types register their rules.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
