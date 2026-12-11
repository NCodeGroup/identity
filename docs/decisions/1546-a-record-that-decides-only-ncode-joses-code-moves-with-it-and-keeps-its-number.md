# 1546. A record that decides only NCode.Jose's code moves with it and keeps its number

- **Status:** Accepted
- **Date:** 2026-12-06
- **Deciders:** NCode Group

## Context

This repository holds the decisions of NCode.Identity and its platform
([ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md)). A
product in a repository of its own holds its decisions beside its code, as NCode.Buffers does, and a record of another
NCode repository is cited as `<owner>/<repo> ADR-NNNN`, linked at a release tag
([`docs/decisions/README.md`](README.md)), as
[ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md)
cites
[NCodeGroup/Buffers ADR-1031](https://github.com/NCodeGroup/Buffers/blob/main/docs/decisions/1031-a-strict-base64url-format-decodes-only-the-canonical-unpadded-text-jose-requires.md).

A record is rewritten in place and relates to no other family record
([ADR-1508](1508-a-decision-record-is-rewritten-when-its-decision-changes-and-relates-only-to-template-records.md)), and
[`build/adr-index.ps1`](../../build/adr-index.ps1) fails a citation of a number that names no record here unless it
links another repository.

Some records decide only the stack's code and mention NCode.Identity's uses as examples; others decide both the stack
and NCode.Identity.

## Decision

**A record whose every decision governs the product's code moves to `NCodeGroup/Jose` with its number, file name and
text. A record that decides both is split on the move, its product decisions going to a record of the product's
repository. A record the product holds whole under another number leaves this repository. A record that stays cites the
product's as `NCodeGroup/Jose ADR-NNNN`, linked at the release tag that first holds it.**

1. **Records that move:**
   [NCodeGroup/Jose ADR-1068](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1068-elliptic-curves-are-one-extensible-catalog-and-an-imported-point-is-checked-against-its-curve.md),
   [NCodeGroup/Jose ADR-1118](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1118-ml-dsa-post-quantum-signatures-ship-in-the-core-libraries-over-the-bcl-mldsa-type.md),
   [NCodeGroup/Jose ADR-1119](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1119-a-di-free-jwk-package-models-keys-sets-and-thumbprints-and-key-types-register-their-rules.md),
   [NCodeGroup/Jose ADR-1122](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1122-jwt-claim-values-map-to-and-from-json-by-their-declared-type-alone.md),
   [NCodeGroup/Jose ADR-1126](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1126-the-ecdh-es-concat-kdf-digest-is-sha-256-and-a-test-oracle-must-conform-to-the-rfc.md),
   [NCodeGroup/Jose ADR-1154](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md),
   [NCodeGroup/Jose ADR-1282](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1282-the-jose-library-implements-neither-none-nor-rsa1-5-and-a-failed-jwe-decryption-reveals-no-cause.md),
   [NCodeGroup/Jose ADR-1389](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1389-one-algorithm-name-serves-every-key-type-and-curve-it-declares-and-ecdh-es-agreements-are-registered.md),
   [NCodeGroup/Jose ADR-1390](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1390-the-opt-in-eddsa-package-implements-ed25519-ed448-x25519-and-x448-clean-room-over-okp-keys.md),
   [NCodeGroup/Jose ADR-1392](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1392-ecdsa-and-eddsa-algorithms-are-fully-specified-and-bound-to-their-curve-and-es256k-is-opt-in.md),
   [NCodeGroup/Jose ADR-1405](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1405-selective-disclosure-jwts-are-an-opt-in-package-that-issues-presents-and-verifies-over-the-jwt-validator.md),
   [NCodeGroup/Jose ADR-1409](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1409-cose-messages-are-an-opt-in-package-family-over-system-formats-cbor-and-the-familys-keys-and-algorithms.md),
   [NCodeGroup/Jose ADR-1410](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1410-a-cwt-is-validated-fail-closed-and-its-claims-are-read-only-after-its-cose-layer-verifies.md)
   and
   [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md).
   [NCodeGroup/Secrets ADR-1540](https://github.com/NCodeGroup/Secrets/blob/v0.1.0/docs/decisions/1540-a-secret-keys-private-material-stays-encrypted-in-memory-under-a-per-process-aes-gcm-key-behind-the-key-models-seam.md),
   a record of the key model, moves to `NCodeGroup/Secrets`, which holds NCode.Secrets' decisions, and is cited as
   `NCodeGroup/Secrets ADR-NNNN`. A mention of an NCode.Identity use in them (OpenID, tenants, the management API, the
   protocol client) is an example, which the moved text drops, and a moved record cites only the product's records,
   never an NCode.Identity one.
2. **A moved record keeps its number** and file name, and the number is never taken again here. The product's repository
   numbers its other records above the highest number it holds, and a citation across repositories names its repository.
3. **Records that split:**
   - [ADR-1067](1067-the-management-api-publishes-one-composable-capabilities-document-that-only-an-authenticated-management-caller-reads.md)
     (decision 3, key types as registered descriptors, goes; the capabilities document stays);
   - [ADR-1104](1104-caller-supplied-public-keys-are-imported-through-the-key-types-descriptor-and-stored-by-an-encoding-independent-of-the-key-type.md)
     (decisions 1, 3 to 6 and 9 go; 2, 7, 8 and 10, persistence and import, stay);
   - [ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md)
     (the readers and their strictness go; the rule that NCode.Identity reads every `NumericDate` and whole number a
     remote party sends through them stays);
   - ADR-1266 (its implementation notes on the EdDsa primitives go, and the product's repository records the same buffer
     rules for its own code; every decision stays for NCode.Identity's code);
   - [ADR-1278](1278-token-validation-failures-carry-a-machine-readable-code-set-where-the-failure-is-detected.md)
     (decisions 2 to 5 and the JWT half of 1 and 9 go; 6 to 8 and the protocol client's half stay);
   - [ADR-1398](1398-tenant-provisioning-and-secret-creation-share-one-key-resolver-and-a-stored-asymmetric-key-is-checked-by-its-public-half.md)
     (decisions 1 to 4 go; 5 to 8, provisioning and tenant keys, stay);
   - [ADR-1471](1471-a-tenants-signing-and-encryption-keys-can-be-held-in-a-key-management-service.md) (decisions 1, 2,
     5, 12, 13 and 14, the remote key types, their kinds, local verification, successors, rows and permissions, go; 3, 4
     and 6 to 11, a tenant's stored shape, loading, creation, custody and rollover, stay);
   - [ADR-1472](1472-every-ncode-identity-caller-awaits-signing-and-content-key-unwrapping-and-nothing-synchronous-signs.md)
     (decisions 1, 2 and 4 to 8 go, with 3 for the product's callers; 3 stays for NCode.Identity's callers);
   - [ADR-1474](1474-ncode-identity-names-each-remote-keys-group-under-its-own-prefix-and-each-host-registers-the-providers-its-role-needs.md)
     (decisions 1 to 11 go, and 13 but for how the OP and console hosts register providers; 12, the group name secrets
     persistence computes, and those two sentences stay);
   - [ADR-1478](1478-a-background-job-destroys-the-key-management-service-keys-that-no-stored-secret-names.md)
     (decisions 3 and 9 to 12, how a provider lists, retags, locates and recoverably destroys keys and the permissions
     its calls need, go; 1, 2 and 4 to 8, the sweep, stay);
   - [ADR-1539](1539-secrets-management-is-ncode-identity-secrets-abstractions-over-the-ncode-secrets-key-model-and-neither-product-references-it.md)
     (decisions 1 and 2 go; 3 to 5 stay);
   - [ADR-1542](1542-each-key-management-service-has-a-key-wrapper-package-in-ncode-identity-that-uses-its-ncode-secrets-providers-client-and-applies-key-residency-to-both.md)
     (decisions 1, 2 and 5 go; 3 and 4 stay);
   - [ADR-1543](1543-ncode-identity-json-keeps-the-persisted-payload-serializer-and-ncode-identity-time-the-periods-over-ncode-jose-json-and-ncode-jose-time.md)
     (decisions 1 and 3 go; 2, 4 and 5 stay).
4. **Records the move rewrites.**
   [ADR-1544](1544-ncode-identity-references-the-ncode-jose-product-only-as-packages-from-nuget-org.md) and
   [ADR-1545](1545-ncode-identity-takes-the-ncode-jose-and-ncode-secrets-products-releases-through-directory-packages-props.md) decide how
   the product lives in this repository; the move rewrites ADR-1544 to say that NCode.Identity references the product
   only as packages from nuget.org, and ADR-1545 to say that NCode.Identity takes the product's releases through
   [`Directory.Packages.props`](../../Directory.Packages.props).
5. **Records that stay:** every other record,
   [ADR-1280](1280-the-protocol-client-validates-and-decrypts-every-provider-issued-jwt-through-one-core-under-registered-algorithms.md),
   [ADR-1500](1500-every-package-names-one-capability-under-the-ncode-identity-prefix-as-an-abstractions-and-implementation-pair.md),
   ADR-1502,
   [ADR-1541](1541-the-registration-builder-is-ncode-registration-a-standalone-package-in-a-repository-of-its-own.md)
   and this one among them; the product's repository records its own engineering rules, citing this repository's where
   it takes the same rule.
6. **ADR-1502 with the product elsewhere.** The move rewrites ADR-1502: `NCodeGroup/identity` holds NCode.Identity's
   packages; NCode.Jose is a product of its own whose code, decisions and issues are in `NCodeGroup/Jose`, as
   NCode.Buffers' are in `NCodeGroup/Buffers`; a change NCode.Identity needs in it starts as an issue there; and
   NCode.Identity's decisions on how it uses the product stay here. Its decision 7 names the product's packages by
   [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md).
7. **A record the product holds under another number.** A record whose decision a record of `NCodeGroup/Jose` holds
   whole under a number of its own leaves this repository: its file and its index row are removed, its number is retired
   and never taken again here, and each citation of it here names the product's record as `NCodeGroup/Jose ADR-NNNN`,
   linked at the release tag that first holds it. The product's record names the one it holds, linked at a release tag
   of this repository that has it.
   [NCodeGroup/Jose ADR-1580](https://github.com/NCodeGroup/Jose/blob/v0.5.4/docs/decisions/1580-dpop-proofs-are-created-and-validated-by-one-jose-service-and-their-stateful-checks-stay-with-the-caller.md)
   holds the DPoP proof service's decision this way.

## Options considered

- **Every record stays here, cited from the product's repository.** Rejected: the product's decisions would live where
  its contributors do not work, and a change to one would take a pull request here.
- **Moved records renumbered from 1000.** Rejected: every citation in moved and staying text changes, and a number a
  reader knows names another record.
- **A copy in each repository.** Rejected: two texts of one decision drift (ADR-1508).
- **Move by rule, keep numbers, split mixed records (chosen).**

## Consequences

- The story that moves the product moves and splits these records, rewrites ADR-1502, ADR-1544 and ADR-1545, and writes
  every citation here of a moved record as `NCodeGroup/Jose ADR-NNNN`, or `NCodeGroup/Secrets ADR-NNNN` for a record
  NCode.Secrets holds, with its link, which [`build/adr-index.ps1`](../../build/adr-index.ps1) reads as another
  repository's.
- Smell: a moved record that cites an NCode.Identity record, a number taken twice here, one decision stated in both
  repositories, or a record here whose decision a record of the product holds whole.

## References

- [ADR-1266](1266-binary-data-uses-bufferfactory-rentals-with-explicit-sensitivity-and-text-only-strict-encodings.md) —
  the buffer rules and the cross-repository citation
- [ADR-1502](1502-code-a-self-hoster-could-use-is-public-and-identity-holds-the-products-and-platforms-decisions.md) —
  what this repository holds
- [ADR-1508](1508-a-decision-record-is-rewritten-when-its-decision-changes-and-relates-only-to-template-records.md) — a
  record is rewritten in place
- [NCodeGroup/Jose ADR-1538](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1538-the-jose-stack-is-the-ncode-jose-product-and-its-packages-are-named-for-the-specifications-they-implement.md)
  — the product's package names
- [NCodeGroup/Jose ADR-1580](https://github.com/NCodeGroup/Jose/blob/v0.5.4/docs/decisions/1580-dpop-proofs-are-created-and-validated-by-one-jose-service-and-their-stateful-checks-stay-with-the-caller.md)
  — a record the product holds under another number
- [ADR-1544](1544-ncode-identity-references-the-ncode-jose-product-only-as-packages-from-nuget-org.md) — the product's
  boundary
- [ADR-1545](1545-ncode-identity-takes-the-ncode-jose-and-ncode-secrets-products-releases-through-directory-packages-props.md) — the
  product's version
- [`docs/decisions/README.md`](README.md) — the citation of another repository's record
- [`build/adr-index.ps1`](../../build/adr-index.ps1) — the citation check
- [#1012](https://github.com/NCodeGroup/identity/issues/1012) (this decision)
- [#1076](https://github.com/NCodeGroup/identity/issues/1076) (a record held under another number)
