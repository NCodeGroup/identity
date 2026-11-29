# NCode.Identity.Cose.Abstractions

The contracts of CBOR Object Signing and Encryption (COSE, RFC 9052 / 9053) for NCode.Identity: the labels and values of
COSE maps, the algorithm, key type and curve vocabularies as registered data, the signer, recipient and verification
parameters, the `COSE_Key` converter, the `ICoseSerializer` and the `CoseLibrary` marker.

## Registration

The package holds contracts only and registers nothing: `AddCoseLibrary()` from `NCode.Identity.Cose` registers their
implementations.

## Related Packages

- `NCode.Identity.Cose` is the implementation.
- `NCode.Identity.Cwt.Abstractions` builds the CWT contracts on these.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [COSE and CWT](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/cose-and-cwt.md)
- [ADR-1409](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1409-cose-messages-are-an-opt-in-package-family-over-system-formats-cbor-and-the-familys-keys-and-algorithms.md):
  COSE messages are an opt-in package family.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
