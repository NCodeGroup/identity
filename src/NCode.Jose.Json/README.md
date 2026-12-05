# NCode.Jose.Json

The JSON value model that JOSE, JWT, COSE and CWT share and OAuth and OpenID Connect build on: `NumericDate` coercion
(`DateCoercion`), claim sets as object graphs (`ObjectGraphExtensions`, `ObjectJsonConverter`), strict claim reads on
`JsonElement` (`JsonElements`) and the strict whole-number converter (`WholeInt32JsonConverter`).

A value a remote party sends, such as a `NumericDate` or a whole number, is read strictly through one set of readers
([ADR-1123](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md)).

## Registration

The package registers nothing: its types are static readers, converters and extension methods.

## Related Packages

- A foundation of the NCode.Jose product that any of its packages and any NCode.Identity package may reference; it
  references `NCode.Buffers` and nothing else
  ([ADR-1543](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1543-the-json-value-model-and-the-whole-second-time-helpers-go-with-ncode-jose-and-the-payload-serializer-and-periods-stay.md)).
- `NCode.Identity.Jwk`, `NCode.Identity.Jose` and `NCode.Identity.Jwt` build their key, token and claim models on it.
- `NCode.Identity.Json` holds NCode.Identity's serializer of the payloads stored at rest as JSON.

## Documentation

- [NCode.Identity](https://github.com/NCodeGroup/identity#readme), the family's overview: what it is, its packages and
  how they compose.
- [ADR-1266](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md):
  text only through strict encodings, such as the strict base64url that `JsonElements` decodes a claim's bytes from.
- NCode.Identity is pre-release: its API, settings and stored formats change without a deprecation cycle
  ([ADR-1025](https://github.com/NCodeGroup/identity/blob/main/docs/decisions/1025-the-family-is-greenfield-and-pre-release-tracks-its-public-api-and-models-auth0-parity-plus.md)).
