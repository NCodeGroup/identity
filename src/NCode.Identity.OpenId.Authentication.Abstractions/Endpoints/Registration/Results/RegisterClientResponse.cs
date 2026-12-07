// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using JetBrains.Annotations;
using NCode.Buffers;
using NCode.Identity.Secrets.Persistence;

namespace NCode.Identity.OpenId.Authentication.Endpoints.Registration.Results;

/// <summary>
/// Contains the client information response returned by the dynamic client registration endpoint (RFC 7591 §3.2.1)
/// and by the per-client registration management endpoint (RFC 7592). It echoes the registered client metadata and
/// adds the server-assigned registration fields.
/// </summary>
[PublicAPI]
public sealed record RegisterClientResponse
{
    /// <summary>
    /// Gets the unique client identifier assigned by the authorization server.
    /// </summary>
    [JsonPropertyName("client_id")]
    public required string ClientId { get; init; }

    /// <summary>
    /// Gets the client secret assigned by the authorization server, when the client is confidential. The
    /// secret is revealed only in the registration response and is never returned again.
    /// </summary>
    [JsonPropertyName("client_secret")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(RevealedSecretJsonConverter))]
    public Secret<char>? ClientSecret { get; init; }

    /// <summary>
    /// Gets the time at which the client identifier was issued, as the number of seconds since the Unix epoch.
    /// </summary>
    [JsonPropertyName("client_id_issued_at")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ClientIdIssuedAt { get; init; }

    /// <summary>
    /// Gets the time at which the client secret expires, as the number of seconds since the Unix epoch, or
    /// <c>0</c> if the secret does not expire. Present only when a client secret was issued.
    /// </summary>
    [JsonPropertyName("client_secret_expires_at")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ClientSecretExpiresAt { get; init; }

    /// <summary>
    /// Gets the access token the client uses to read, update, or delete its own registration at the registration
    /// management endpoint (RFC 7592), as text in a <see cref="Secret{T}"/> that never prints it. Revealed only in the
    /// registration response.
    /// </summary>
    [JsonPropertyName("registration_access_token")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(RevealedSecretJsonConverter))]
    public Secret<char>? RegistrationAccessToken { get; init; }

    /// <summary>
    /// Gets the fully qualified URL of the client's registration management endpoint (RFC 7592).
    /// </summary>
    [JsonPropertyName("registration_client_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RegistrationClientUri { get; init; }

    /// <summary>
    /// Gets the identifier of the resource server the client is bound to and introspects for, or <c>null</c> for an
    /// ordinary client. The binding comes from the initial access token the client registered with and never changes,
    /// so the server reports it and ignores the member in a request.
    /// </summary>
    // See ADR-1192.
    [JsonPropertyName("resource_server_id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResourceServerId { get; init; }

    /// <summary>
    /// Gets the array of redirection URI strings the client may use in authorization requests.
    /// </summary>
    [JsonPropertyName("redirect_uris")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? RedirectUris { get; init; }

    /// <summary>
    /// Gets the client authentication method registered for the token endpoint.
    /// </summary>
    [JsonPropertyName("token_endpoint_auth_method")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TokenEndpointAuthMethod { get; init; }

    /// <summary>
    /// Gets the array of OAuth 2.0 grant types registered for the client.
    /// </summary>
    [JsonPropertyName("grant_types")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? GrantTypes { get; init; }

    /// <summary>
    /// Gets the array of OAuth 2.0 response types registered for the client, each a whole <c>response_type</c> value
    /// in canonical form (its names in ordinal order); empty for a client that does not use the authorization
    /// endpoint.
    /// </summary>
    [JsonPropertyName("response_types")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? ResponseTypes { get; init; }

    /// <summary>
    /// Gets the subject identifier type (<c>public</c> or <c>pairwise</c>) registered for the client
    /// (OpenID Connect Core 1.0 §8).
    /// </summary>
    [JsonPropertyName("subject_type")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SubjectType { get; init; }

    /// <summary>
    /// Gets the URL referencing the client's sector identifier document registered for the client
    /// (OpenID Connect Core 1.0 §8.1).
    /// </summary>
    [JsonPropertyName("sector_identifier_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SectorIdentifierUri { get; init; }

    /// <summary>
    /// Gets the human-readable name of the client to be presented to the end user.
    /// </summary>
    [JsonPropertyName("client_name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClientName { get; init; }

    /// <summary>
    /// Gets the URL of the home page of the client.
    /// </summary>
    [JsonPropertyName("client_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClientUri { get; init; }

    /// <summary>
    /// Gets the URL that references a logo for the client.
    /// </summary>
    [JsonPropertyName("logo_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LogoUri { get; init; }

    /// <summary>
    /// Gets the space-separated list of scope values registered for the client.
    /// </summary>
    [JsonPropertyName("scope")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Scope { get; init; }

    /// <summary>
    /// Gets the array of ways to contact people responsible for the client, typically email addresses.
    /// </summary>
    [JsonPropertyName("contacts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Contacts { get; init; }

    /// <summary>
    /// Gets the URL that points to a human-readable terms of service document for the client.
    /// </summary>
    [JsonPropertyName("tos_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TosUri { get; init; }

    /// <summary>
    /// Gets the URL that points to a human-readable privacy policy document for the client.
    /// </summary>
    [JsonPropertyName("policy_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PolicyUri { get; init; }

    /// <summary>
    /// Gets the URL referencing the client's JSON Web Key Set document, which contains the client's public keys.
    /// </summary>
    [JsonPropertyName("jwks_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JwksUri { get; init; }

    /// <summary>
    /// Gets the expected subject distinguished name (RFC 4514) of the certificate a PKI-validated
    /// <c>tls_client_auth</c> client presents (RFC 8705 §2.1.2); such a client registers exactly one identity.
    /// </summary>
    [JsonPropertyName("tls_client_auth_subject_dn")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TlsClientAuthSubjectDn { get; init; }

    /// <summary>
    /// Gets the expected <c>dNSName</c> subject alternative name of the certificate a PKI-validated
    /// <c>tls_client_auth</c> client presents (RFC 8705 §2.1.2); such a client registers exactly one identity.
    /// </summary>
    [JsonPropertyName("tls_client_auth_san_dns")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TlsClientAuthSanDns { get; init; }

    /// <summary>
    /// Gets the expected <c>uniformResourceIdentifier</c> subject alternative name of the certificate a PKI-validated
    /// <c>tls_client_auth</c> client presents (RFC 8705 §2.1.2); such a client registers exactly one identity.
    /// </summary>
    [JsonPropertyName("tls_client_auth_san_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TlsClientAuthSanUri { get; init; }

    /// <summary>
    /// Gets the expected <c>iPAddress</c> subject alternative name of the certificate a PKI-validated
    /// <c>tls_client_auth</c> client presents (RFC 8705 §2.1.2); such a client registers exactly one identity.
    /// </summary>
    [JsonPropertyName("tls_client_auth_san_ip")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TlsClientAuthSanIp { get; init; }

    /// <summary>
    /// Gets the expected <c>rfc822Name</c> subject alternative name of the certificate a PKI-validated
    /// <c>tls_client_auth</c> client presents (RFC 8705 §2.1.2); such a client registers exactly one identity.
    /// </summary>
    [JsonPropertyName("tls_client_auth_san_email")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TlsClientAuthSanEmail { get; init; }

    /// <summary>
    /// Gets whether the client's access tokens must be bound to its mutual-TLS certificate (RFC 8705 §3.4).
    /// </summary>
    [JsonPropertyName("tls_client_certificate_bound_access_tokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? TlsClientCertificateBoundAccessTokens { get; init; }

    /// <summary>
    /// Gets whether the client always presents a DPoP proof at the token endpoint, so its access tokens are bound to
    /// its DPoP key (RFC 9449 §5.2); <see langword="false"/> when omitted.
    /// </summary>
    [JsonPropertyName("dpop_bound_access_tokens")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? DPoPBoundAccessTokens { get; init; }

    /// <summary>
    /// Gets the client's JSON Web Key Set document value, which contains the client's public keys.
    /// </summary>
    [JsonPropertyName("jwks")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Jwks { get; init; }

    /// <summary>
    /// Gets the unique identifier string assigned by the client developer or software publisher.
    /// </summary>
    [JsonPropertyName("software_id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SoftwareId { get; init; }

    /// <summary>
    /// Gets the version identifier string for the client software identified by <see cref="SoftwareId"/>.
    /// </summary>
    [JsonPropertyName("software_version")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SoftwareVersion { get; init; }

    /// <summary>
    /// Gets the JWS <c>alg</c> the client requires for signing its ID tokens (OpenID Connect Dynamic Client Registration 1.0 §2); <c>RS256</c> when omitted.
    /// </summary>
    [JsonPropertyName("id_token_signed_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IdTokenSignedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>alg</c> the client requires for encrypting its ID tokens to its public key (OpenID Connect Dynamic Client Registration 1.0 §2); ID tokens are not encrypted when omitted.
    /// </summary>
    [JsonPropertyName("id_token_encrypted_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IdTokenEncryptedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>enc</c> the client requires for encrypting its ID tokens (OpenID Connect Dynamic Client Registration 1.0 §2); <c>A128CBC-HS256</c> when omitted, and allowed only with <see cref="IdTokenEncryptedResponseAlg"/>.
    /// </summary>
    [JsonPropertyName("id_token_encrypted_response_enc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IdTokenEncryptedResponseEnc { get; init; }

    /// <summary>
    /// Gets the JWS <c>alg</c> the client requires for signing its UserInfo responses (OpenID Connect Dynamic Client Registration 1.0 §2); UserInfo responses are not signed when omitted.
    /// </summary>
    [JsonPropertyName("userinfo_signed_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UserInfoSignedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>alg</c> the client requires for encrypting its UserInfo responses to its public key (OpenID Connect Dynamic Client Registration 1.0 §2); UserInfo responses are not encrypted when omitted.
    /// </summary>
    [JsonPropertyName("userinfo_encrypted_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UserInfoEncryptedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>enc</c> the client requires for encrypting its UserInfo responses (OpenID Connect Dynamic Client Registration 1.0 §2); <c>A128CBC-HS256</c> when omitted, and allowed only with <see cref="UserInfoEncryptedResponseAlg"/>.
    /// </summary>
    [JsonPropertyName("userinfo_encrypted_response_enc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UserInfoEncryptedResponseEnc { get; init; }

    /// <summary>
    /// Gets the JWS <c>alg</c> the client requires for signing its JWT introspection responses (RFC 9701 §6); <c>RS256</c> when omitted. Registered only by a client bound to a resource server.
    /// </summary>
    // See ADR-1192.
    [JsonPropertyName("introspection_signed_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IntrospectionSignedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>alg</c> the client requires for encrypting its JWT introspection responses to its public key (RFC 9701 §6); introspection responses are not encrypted when omitted. Registered only by a client bound to a resource server.
    /// </summary>
    // See ADR-1192.
    [JsonPropertyName("introspection_encrypted_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IntrospectionEncryptedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>enc</c> the client requires for encrypting its JWT introspection responses (RFC 9701 §6); <c>A128CBC-HS256</c> when omitted, and allowed only with <see cref="IntrospectionEncryptedResponseAlg"/>.
    /// </summary>
    [JsonPropertyName("introspection_encrypted_response_enc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IntrospectionEncryptedResponseEnc { get; init; }

    /// <summary>
    /// Gets the JWS <c>alg</c> the client requires for signing its JWT-secured authorization responses (JARM §3); <c>RS256</c> when omitted.
    /// </summary>
    [JsonPropertyName("authorization_signed_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AuthorizationSignedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>alg</c> the client requires for encrypting its JWT-secured authorization responses to its public key (JARM §3); authorization responses are signed only when omitted.
    /// </summary>
    [JsonPropertyName("authorization_encrypted_response_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AuthorizationEncryptedResponseAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>enc</c> the client requires for encrypting its JWT-secured authorization responses (JARM §3); <c>A128CBC-HS256</c> when omitted, and allowed only with <see cref="AuthorizationEncryptedResponseAlg"/>.
    /// </summary>
    [JsonPropertyName("authorization_encrypted_response_enc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AuthorizationEncryptedResponseEnc { get; init; }

    /// <summary>
    /// Gets the JWS <c>alg</c> every request object from the client must be signed with (OpenID Connect Dynamic Client Registration 1.0 §2); any algorithm the server permits when omitted.
    /// </summary>
    [JsonPropertyName("request_object_signing_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RequestObjectSigningAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>alg</c> the client uses when it encrypts a request object to the server (OpenID Connect Dynamic Client Registration 1.0 §2); an encrypted request object must use it when registered.
    /// </summary>
    [JsonPropertyName("request_object_encryption_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RequestObjectEncryptionAlg { get; init; }

    /// <summary>
    /// Gets the JWE <c>enc</c> the client uses when it encrypts a request object to the server (OpenID Connect Dynamic Client Registration 1.0 §2); an encrypted request object must use it when registered.
    /// </summary>
    [JsonPropertyName("request_object_encryption_enc")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RequestObjectEncryptionEnc { get; init; }

    /// <summary>
    /// Gets the JWS <c>alg</c> the client signs its token endpoint authentication assertions with (OpenID Connect Dynamic Client Registration 1.0 §2); any algorithm the server permits when omitted.
    /// </summary>
    [JsonPropertyName("token_endpoint_auth_signing_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TokenEndpointAuthSigningAlg { get; init; }

    /// <summary>
    /// Gets the CIBA token delivery mode the client uses: <c>poll</c>, <c>ping</c>, or <c>push</c> (CIBA Core 1.0 §4); <c>poll</c> when omitted.
    /// </summary>
    [JsonPropertyName("backchannel_token_delivery_mode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackchannelTokenDeliveryMode { get; init; }

    /// <summary>
    /// Gets the HTTPS endpoint the server sends CIBA ping and push notifications to (CIBA Core 1.0 §4); required for the <c>ping</c> and <c>push</c> delivery modes.
    /// </summary>
    [JsonPropertyName("backchannel_client_notification_endpoint")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackchannelClientNotificationEndpoint { get; init; }

    /// <summary>
    /// Gets the asymmetric JWS <c>alg</c> every signed CIBA authentication request from the client must use (CIBA Core 1.0 §4); any algorithm the server permits when omitted.
    /// </summary>
    [JsonPropertyName("backchannel_authentication_request_signing_alg")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackchannelAuthenticationRequestSigningAlg { get; init; }

    /// <summary>
    /// Gets whether the client supports the CIBA <c>user_code</c> parameter (CIBA Core 1.0 §4); <see langword="false"/> when omitted, and <see langword="true"/> only when the server supports it.
    /// </summary>
    [JsonPropertyName("backchannel_user_code_parameter")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BackchannelUserCodeParameter { get; init; }

    /// <summary>
    /// Gets the URL the server POSTs a <c>logout_token</c> to when one of the client's sessions ends (OpenID Connect Back-Channel Logout 1.0 §2.2); an absolute https URI without a fragment. No logout token is sent when omitted.
    /// </summary>
    [JsonPropertyName("backchannel_logout_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BackchannelLogoutUri { get; init; }

    /// <summary>
    /// Gets whether the client requires a <c>sid</c> claim in every <c>logout_token</c> it receives (OpenID Connect Back-Channel Logout 1.0 §2.2); <see langword="false"/> when omitted.
    /// </summary>
    [JsonPropertyName("backchannel_logout_session_required")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BackchannelLogoutSessionRequired { get; init; }

    /// <summary>
    /// Gets the URLs the end-session endpoint may redirect the user agent to after logout (OpenID Connect RP-Initiated Logout 1.0 §3.1). No post-logout redirect is permitted when omitted.
    /// </summary>
    [JsonPropertyName("post_logout_redirect_uris")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? PostLogoutRedirectUris { get; init; }

    /// <summary>
    /// Gets the URL the server renders in an iframe to log the client out (OpenID Connect Front-Channel Logout 1.0 §2). The client is not notified through the front channel when omitted.
    /// </summary>
    [JsonPropertyName("frontchannel_logout_uri")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FrontchannelLogoutUri { get; init; }

    /// <summary>
    /// Gets whether the client requires the <c>iss</c> and <c>sid</c> query parameters on its <c>frontchannel_logout_uri</c> (OpenID Connect Front-Channel Logout 1.0 §2); <see langword="false"/> when omitted.
    /// </summary>
    [JsonPropertyName("frontchannel_logout_session_required")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? FrontchannelLogoutSessionRequired { get; init; }
}
