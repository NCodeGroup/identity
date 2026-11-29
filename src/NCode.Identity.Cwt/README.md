# NCode.Identity.Cwt

Opt-in CBOR Web Tokens (CWT, RFC 8392) for NCode.Identity over its COSE library: issuance as `COSE_Sign1` or
`COSE_Mac0`, optionally inside `COSE_Encrypt0` or `COSE_Encrypt`, and fail-closed validation of algorithms, keys,
issuer, audience, lifetime and token type. A token's claims are read only after its COSE layer verifies.

## Registration

`builder.AddCwtLibrary()` extends the `IServiceBuilder<CoseLibrary>` that `AddCoseLibrary()` returns, registers
`ICwtIssuer` and `ICwtValidator`, and returns `IServiceBuilder<CwtLibrary>`.

```csharp
services.AddSecretsLibrary().AddJoseLibrary().AddCoseLibrary().AddCwtLibrary();
```

## Related Packages

- `NCode.Identity.Cwt.Abstractions` holds the contracts this package implements.
- `NCode.Identity.Cose` is the COSE library it builds on.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [COSE and CWT](https://github.com/NCodeGroup/identity/blob/main/docs/capabilities/cose-and-cwt.md)
- [ADR-1410](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1410-a-cwt-is-validated-fail-closed-and-its-claims-are-read-only-after-its-cose-layer-verifies.md):
  a CWT is validated fail-closed and its claims are read only after its COSE layer verifies.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
