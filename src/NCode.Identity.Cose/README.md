# NCode.Identity.Cose

Opt-in CBOR Object Signing and Encryption (COSE, RFC 9052 / 9053) for NCode.Identity over `System.Formats.Cbor`:
`COSE_Sign1`, `COSE_Sign`, `COSE_Mac0`, `COSE_Mac`, `COSE_Encrypt0` and `COSE_Encrypt` with the family's JOSE algorithms
and secret keys, and public `COSE_Key` and `COSE_KeySet` conversion.

## Registration

`builder.AddCoseLibrary()`, or `builder.AddCoseLibrary(options => …)` to configure `CoseOptions`, extends the
`IServiceBuilder<JoseLibrary>` that `AddJoseLibrary()` returns. It registers `ICoseSerializer`, `ICoseKeyConverter` and
the default COSE algorithms, key types and curves with their catalogs, validates the options when the host starts, and
returns `IServiceBuilder<CoseLibrary>`. `AddCoseAlgorithm(…)` on that builder registers a further algorithm.

## Related Packages

- `NCode.Identity.Cose.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Cwt` builds CBOR Web Tokens on it, and `NCode.Identity.Jose` supplies the algorithms and keys.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [COSE and CWT](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/cose-and-cwt.md)
- [ADR-1409](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1409-cose-messages-are-an-opt-in-package-family-over-system-formats-cbor-and-the-familys-keys-and-algorithms.md):
  COSE messages are an opt-in package family over System.Formats.Cbor and the family's keys and algorithms.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
