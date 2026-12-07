# 1275. The protocol client pushes authorization requests whenever the provider offers PAR

- **Status:** Accepted
- **Date:** 2026-10-27
- **Deciders:** NCode Group

## Context

The backend-for-frontend ([design](../backend-for-frontend.md) §5.1, issue #123) sends its authorization requests
through Pushed Authorization Requests (PAR) when the provider advertises `pushed_authorization_request_endpoint`, and
never falls back to the front channel when PAR is required. The NCode OP implements PAR
([ADR-1089](1089-a-pushed-authorization-request-is-a-single-use-client-bound-grant-expanded-before-anything-is-trusted.md)).
`IAuthorizationRequestClient` in `NCode.Identity.OpenId.Client` turns an authorization-code + PKCE `S256` request into
the URL the browser is redirected to, under RFC 9126. The protocol client is described in
[ADR-1285](1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md).

## Decision

**The protocol client has one entry point, `IAuthorizationRequestClient.CreateAuthorizationUriAsync`, that decides the
channel: it pushes the request whenever the provider advertises a PAR endpoint, requires PAR when the provider or the
client registration demands it, and returns a PAR endpoint's OAuth error as data.**

1. **One entry point that decides the channel.** `CreateAuthorizationUriAsync(registration, request, ct)` returns the
   authorization URL. It pushes whenever the provider advertises `pushed_authorization_request_endpoint` and never falls
   back to the front channel when PAR is required, so a caller cannot skip PAR. There is no public push-only API.
2. **PAR is required** when the provider advertises `require_pushed_authorization_requests` (RFC 9126 §5) or
   `ClientRegistration.RequirePushedAuthorizationRequests` is `true`, which mirrors the registered client metadata of
   the same name (RFC 9126 §6), as `BackchannelLogoutSessionRequired` mirrors its metadata
   ([ADR-1274](1274-the-protocol-client-validates-logout-tokens-and-records-each-only-after-the-client-handles-it.md)).
   Required but no PAR endpoint throws `OpenIdProviderException` and nothing is sent.
3. **Code flow and PKCE `S256` only** (RFC 9700). The client always writes `response_type=code` and
   `code_challenge_method=S256`. The caller passes the `code_verifier` in `AuthorizationRequest` and the client derives
   the challenge, `BASE64URL(SHA-256(ASCII(verifier)))` (RFC 7636 §4.2), so a caller cannot send `plain` or a
   mismatched challenge. The verifier is validated at construction: 43 to 128 characters of `[A-Za-z0-9-._~]`
   (RFC 7636 §4.1). A provider that advertises `code_challenge_methods_supported` without `S256` throws
   `OpenIdProviderException`; an absent list is accepted.
4. **The caller mints `state` and `nonce`.** The BFF stores its transaction under a hash of `state` (design §5.2), so it
   owns the values and the client only writes them.
5. **Open extra parameters.** `AuthorizationRequest.AdditionalParameters` carries `prompt`, `max_age`, `login_hint` and
   any other extension parameter, so the vocabulary is open
   ([ADR-1150](1150-vocabularies-are-open-unless-provably-closed.md)). The dictionary is copied with ordinal
   comparison. Names the client writes itself or that would break the flow are rejected with `ArgumentException` at
   `init`: `response_type`, `client_id`, `redirect_uri`, `state`, `nonce`, `scope`, `resource`, `response_mode`,
   `code_challenge`, `code_challenge_method`, `request_uri`, `client_secret`, `client_assertion`,
   `client_assertion_type` and `dpop_jkt`, which the client writes itself
   ([ADR-1286](1286-the-protocol-client-binds-tokens-with-dpop-whenever-the-provider-supports-it.md)). Empty names are
   rejected too.
6. **Parameter order**, in the front channel and the push body alike: `response_type`, `client_id` (front channel only,
   see point 7), `redirect_uri`, `state`, `code_challenge`, `code_challenge_method`, then `nonce`, `scope` and
   `response_mode` when set, each `resource`, `dpop_jkt`, then each additional parameter.
7. **`client_id` appears exactly once in the push.** RFC 9126 §2.1 sends every authorization request parameter,
   `client_id` included, in the push body. The `ClientRequestSender.PostFormAsync` overload with
   `bool includeClientId` appends `client_id` after client authentication only when the authenticator did not add it, so
   `client_secret_basic` (header only) still sends it, while `private_key_jwt` and `client_secret_post` do not
   duplicate it. The token and revocation requests pass `includeClientId: false`.
8. **Push response** (RFC 9126 §2.2, §2.3). Only `201` with a JSON object whose `request_uri` is a non-empty string and
   whose `expires_in` is a positive whole number succeeds. The client reads `expires_in` with
   `TryGetPropertyWholeInt32`, so a zero fraction such as `60.0` is accepted
   ([ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md);
   [NCodeGroup/Jose ADR-1563](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1563-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-the-readers-of-ncode-jose-json.md)).
   A `201` lacking either throws `OpenIdProviderException`. An OAuth error object, at any status, returns
   `AuthorizationRequestResult` with the `ProtocolError`. Anything else throws `OpenIdProviderException`.
9. **The pushed URL** is `authorization_endpoint` with `client_id` and `request_uri` only (RFC 9126 §4). The
   authorization endpoint is checked with `ProviderUri.TryParseEndpoint` before anything is pushed; a missing or
   unacceptable endpoint throws `OpenIdProviderException`.
10. **Result shape.** `AuthorizationRequestResult` mirrors `TokenResult`: `AuthorizationUri`, `RequestUri`, `ExpiresIn`
    (seconds, as RFC 9126 names it), `IsPushed`, `Error`, `IsSuccess` and `DPoPJwkThumbprint`.
11. **Location.** `DefaultAuthorizationRequestClient` is `internal` in the `Authorization/` folder of
    `NCode.Identity.OpenId.Client`, and the PKCE challenge is a private static method of it.

## Options considered

- **A separate push-only API with the channel chosen by the caller.** Rejected: every caller would re-implement the
  "required" rule and could skip PAR.
- **Accepting a caller-computed `code_challenge`.** Rejected: it allows `plain` or a challenge that does not match the
  verifier.
- **Fixed fields for `prompt`, `max_age` and similar.** Rejected: a closed vocabulary
  ([ADR-1150](1150-vocabularies-are-open-unless-provably-closed.md)).
- **Always adding `client_id` in the push body.** Rejected: `private_key_jwt` and `client_secret_post` already add it,
  so it would be duplicated.
- **One entry point that decides the channel, with open additional parameters and a derived PKCE challenge.** Chosen:
  a caller cannot skip PAR, send `plain` or duplicate `client_id`.

## Consequences

- A consumer calls `CreateAuthorizationUriAsync` and redirects the browser to `AuthorizationUri`; it keeps the
  `code_verifier`, `state` and `nonce` for the callback.
- The BFF callback handles the authorization response (the RFC 9207 `iss` check and the `state` lookup).
- Sender-constraining with `dpop_jkt` is the client's own concern, so a caller cannot supply it as an extension.

## References

- [ADR-1089](1089-a-pushed-authorization-request-is-a-single-use-client-bound-grant-expanded-before-anything-is-trusted.md) — the OP's PAR endpoint
- [ADR-1123](1123-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-shared-readers.md) — whole numbers read from a remote party
- [NCodeGroup/Jose ADR-1563](https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1563-a-numericdate-and-a-whole-number-a-remote-party-sends-are-read-strictly-through-the-readers-of-ncode-jose-json.md) — what the whole-number reader accepts
- [ADR-1150](1150-vocabularies-are-open-unless-provably-closed.md) — open vocabularies
- [ADR-1285](1285-the-protocol-client-is-a-framework-free-library-over-the-familys-jose-stack-and-named-key-rings.md) — the protocol client
- [ADR-1274](1274-the-protocol-client-validates-logout-tokens-and-records-each-only-after-the-client-handles-it.md) — logout-token validation
- [ADR-1286](1286-the-protocol-client-binds-tokens-with-dpop-whenever-the-provider-supports-it.md) — DPoP
- RFC 9126 §2.1, §2.2, §2.3, §4, §5 and §6 (pushed authorization requests)
- RFC 7636 §4.1 and §4.2 (PKCE)
- RFC 9700 (OAuth 2.0 security best current practice)
- Issue #123
