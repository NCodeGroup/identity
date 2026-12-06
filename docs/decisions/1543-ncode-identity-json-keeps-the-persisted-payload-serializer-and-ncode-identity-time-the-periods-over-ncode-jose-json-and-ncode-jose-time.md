# 1543. NCode.Identity.Json keeps the persisted-payload serializer and NCode.Identity.Time the periods, over NCode.Jose.Json and NCode.Jose.Time

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

`NCode.Identity.Json` holds the serializer of the payloads stored at rest, which OpenID and the directory server use,
and two converters only OpenID uses: the types decision 1 lists. NCode.Identity's OpenID, BFF and persistence packages
read JSON through the NCode.Jose product's `NCode.Jose.Json`, whose `JsonElements` is
[ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
decision 6's one helper home, and they read every `NumericDate` and whole number a remote party sends through its strict
readers
([ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md)).

`NCode.Identity.Time` holds `TimerPeriod`, which BFF, OpenID, the directory, secrets persistence and the server use, and
`TimePeriod`, which OpenID authentication alone uses. The whole-second helpers of ADR-1500 decision 7, which the BFF and
OpenID authentication packages use, are `NCode.Jose.Time`'s.

NCode.Jose decides that `NCode.Jose.Json` holds the JSON value model and its strict readers and `NCode.Jose.Time` the
whole-second time helpers
([NCodeGroup/Jose ADR-1566](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1566-ncode-jose-json-holds-the-json-value-model-and-its-strict-readers-and-ncode-jose-time-the-whole-second-time-helpers.md)).

## Decision

**`NCode.Identity.Json` keeps the persisted-payload serializer and the converters only NCode.Identity uses, and
`NCode.Identity.Time` keeps `TimerPeriod` and `TimePeriod`, over `NCode.Jose.Json` and `NCode.Jose.Time`.**

1. **`NCode.Identity.Json`** keeps `IPersistedPayloadSerializer`, `DefaultPersistedPayloadSerializer`,
   `IPersistedPayloadUpcaster`, `PersistedPayloadVersionAttribute`, `DefaultRegistration` with
   `AddPersistedPayloadSerializer()`, `UriJsonConverter`, `UriEnvelope` and
   `DelegatingJsonConverter<TInterface, TImplementation>`, in namespace `NCode.Identity.Json`, and stays a foundation
   package of NCode.Identity.
2. **`NCode.Identity.Time`** keeps `TimerPeriod` and `TimePeriod`, the periods NCode.Identity's settings and tokens
   define; no product package references it.
3. **One home each.** `JsonElements` stays the one JSON helper home for NCode.Identity too, which references
   `NCode.Jose.Json` for it, and binary text goes only through NCode.Buffers' `BinaryTextEncoding`
   ([ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md));
   nothing copies either.

## Options considered

- **`NCode.Identity.Json` whole in the product.** Rejected: the product would carry the identity server's at-rest
  serializer, upcasters and version attribute.
- **`NCode.Identity.Time` whole in the product.** Rejected: timer periods bound NCode.Identity's settings and
  `TimePeriod` is an OpenID model's span; the product uses neither.
- **`UriJsonConverter` and `DelegatingJsonConverter` in the product.** Rejected: only NCode.Identity uses them, and a
  capability one consumer uses belongs with it (ADR-1500 decision 5).
- **Each type where its users are (chosen).**

## Consequences

- The at-rest serializer, its converters and the periods change with NCode.Identity alone, and no release of the product
  carries them.
- Smell: a product package that references `NCode.Identity.Json` or `NCode.Identity.Time`, or a base64url decoder other
  than `BinaryTextEncoding`.

## References

- [ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md) and
  [NCodeGroup/Jose ADR-1563](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1563-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-the-readers-of-ncode-jose-json.md)
  — the rule that NCode.Identity reads through the strict readers, and the readers
- [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md) —
  strict encodings
- [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md)
  — the package naming rule
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [`JsonElements`](https://github.com/NCodeGroup/Jose/blob/v0.5.1/src/NCode.Jose.Json/JsonElements.cs) — the JSON helper home
- [`DefaultPersistedPayloadSerializer`](../../src/NCode.Identity.Json/DefaultPersistedPayloadSerializer.cs) — the
  persisted-payload serializer
- [`TimeProviderExtensions`](https://github.com/NCodeGroup/Jose/blob/v0.5.1/src/NCode.Jose.Time/TimeProviderExtensions.cs) — the whole-second helpers
- [`TimerPeriod`](../../src/NCode.Identity.Time/TimerPeriod.cs) — a period NCode.Identity keeps
- [#1016](https://github.com/NCodeGroup/identity/issues/1016) (builds this decision)
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
