# 1543. The JSON value model and the whole-second time helpers go with NCode.Jose, and the payload serializer and periods stay

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** NCode Group

## Context

`NCode.Identity.Json` holds two groups that name nothing of each other. The JSON value model and its strict readers,
which the JWK, JOSE, EdDSA, SD-JWT, JWT, COSE and CWT packages, the key model and NCode.Identity's OpenID, BFF and
persistence packages use: the types decision 1 lists, among them `JsonElements`,
[ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
decision 6's one helper home, the shared readers of
[ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md), and
`StrictBase64Url`, the one strict base64url decoder
([ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md)
decision 12). And the serializer of the payloads stored at rest, which OpenID and the directory server use, with two
converters only OpenID uses: the types decision 2 lists.

`NCode.Identity.Time` holds the whole-second helpers of ADR-1500 decision 7, which the JWT, CWT, SD-JWT, BFF and OpenID
authentication packages use; `TimerPeriod`, which BFF, OpenID, the directory, secrets persistence and the server use;
and `TimePeriod`, which OpenID authentication alone uses.

## Decision

**`NCode.Jose.Json` takes the JSON value model, its strict readers and `StrictBase64Url`, and `NCode.Jose.Time` takes
the whole-second helpers. `NCode.Identity.Json` keeps the persisted-payload serializer and the converters only
NCode.Identity uses, and `NCode.Identity.Time` keeps `TimerPeriod` and `TimePeriod`.**

1. **`NCode.Jose.Json`**, namespace `NCode.Jose.Json`: `JsonElements`, `DateCoercion`, `ObjectGraphExtensions`,
   `WholeInt32JsonConverter`, `ObjectJsonConverter`, `ObjectJsonConverterOptions`, `ObjectJsonDateStringHandling`,
   `ObjectJsonIntegerHandling`, `ObjectJsonRealHandling` and `StrictBase64Url`. A foundation of the product that any of
   its packages may reference; it references `NCode.Buffers` and nothing else.
2. **`NCode.Identity.Json`** keeps `IPersistedPayloadSerializer`, `DefaultPersistedPayloadSerializer`,
   `IPersistedPayloadUpcaster`, `PersistedPayloadVersionAttribute`, `DefaultRegistration` with
   `AddPersistedPayloadSerializer()`, `UriJsonConverter`, `UriEnvelope` and
   `DelegatingJsonConverter<TInterface, TImplementation>`, in namespace `NCode.Identity.Json`, and stays a foundation
   package of NCode.Identity.
3. **`NCode.Jose.Time`**, namespace `NCode.Jose.Time`: `DateTimeExtensions`, `DateTimeOffsetExtensions` and
   `TimeProviderExtensions`, so a time the product writes equals the `NumericDate` it round-trips through. The JWT, CWT
   and SD-JWT packages and NCode.Identity's BFF and OpenID authentication reference it.
4. **`NCode.Identity.Time`** keeps `TimerPeriod` and `TimePeriod`, the periods NCode.Identity's settings and tokens
   define; no product package references it.
5. **One home each.** `JsonElements` stays the one JSON helper home and `StrictBase64Url` the one strict base64url
   decoder for NCode.Identity too, which references `NCode.Jose.Json` for them; nothing copies them.

## Options considered

- **`NCode.Identity.Json` whole in the product.** Rejected: the product would carry the identity server's at-rest
  serializer, upcasters and version attribute.
- **`NCode.Identity.Time` whole in the product.** Rejected: timer periods bound NCode.Identity's settings and
  `TimePeriod` is an OpenID model's span; the product uses neither.
- **The whole-second helpers in `NCode.Jose.Json`.** Rejected: they are time values, not JSON, and a CWT writes them as
  CBOR.
- **`UriJsonConverter` and `DelegatingJsonConverter` in the product.** Rejected: only NCode.Identity uses them, and a
  capability one consumer uses belongs with it (ADR-1500 decision 5).
- **Each type where its users are (chosen).**

## Consequences

- [#1016](https://github.com/NCodeGroup/identity/issues/1016) builds the split and rewrites ADR-1500 decisions 5, 6 and
  7, ADR-1123 and ADR-1266 decision 12 where they name the packages.
- Smell: a product package that references `NCode.Identity.Json` or `NCode.Identity.Time`, or a second strict base64url
  decoder.

## References

- [ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md) —
  the shared readers
- [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md) —
  strict encodings
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the package naming rule
- [ADR-1538](1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [`JsonElements`](../../src/NCode.Identity.Json/JsonElements.cs) — the JSON helper home
- [`StrictBase64Url`](../../src/NCode.Identity.Json/StrictBase64Url.cs) — the strict base64url decoder
- [`DefaultPersistedPayloadSerializer`](../../src/NCode.Identity.Json/DefaultPersistedPayloadSerializer.cs) — the
  persisted-payload serializer
- [`TimeProviderExtensions`](../../src/NCode.Identity.Time/TimeProviderExtensions.cs) — the whole-second helpers
- [`TimerPeriod`](../../src/NCode.Identity.Time/TimerPeriod.cs) — a period NCode.Identity keeps
- [#1016](https://github.com/NCodeGroup/identity/issues/1016) (builds this decision)
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
