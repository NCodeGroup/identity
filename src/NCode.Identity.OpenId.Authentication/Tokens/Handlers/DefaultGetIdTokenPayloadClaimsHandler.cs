// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Authentication.Tokens.Commands;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.Credentials;
using NCode.Mediator;

namespace NCode.Identity.OpenId.Authentication.Tokens.Handlers;

/// <summary>
/// Provides a default implementation for a <see cref="GetIdTokenPayloadClaimsCommand"/> handler that generates the payload
/// claims for an ID token.
/// </summary>
/// <remarks>
/// This handler is responsible for generating protocol claims and any claims derived from the subject are handled by
/// <see cref="DefaultGetIdTokenSubjectClaimsHandler"/>.
/// </remarks>
internal class DefaultGetIdTokenPayloadClaimsHandler(ISessionService sessionService)
    : ICommandHandler<GetIdTokenPayloadClaimsCommand>,
        ISupportMediatorPriority
{
    private ISessionService SessionService { get; } = sessionService;

    /// <inheritdoc />
    public int MediatorPriority => DefaultMediatorPriorities.Low;

    /// <inheritdoc />
    public async ValueTask HandleAsync(
        GetIdTokenPayloadClaimsCommand command,
        CancellationToken cancellationToken
    )
    {
        var (openIdContext, openIdClient, tokenContext, payloadClaims) = command;
        var (tokenRequest, signingCredentials, _, _) = tokenContext;

        // 'tid' and 'client_id' are JWT access-token claims (RFC 9068 §2.2), not ID-token claims, so they are emitted
        // on the access token only; placing them in the ID token returns data the client did not request (OIDC Core
        // §2 defines the ID-token claim set). 'azp' below is the standard ID-token claim that identifies the client.

        // azp (authorized party)
        // https://openid.net/specs/openid-connect-core-1_0.html#IDToken
        // Identifies the party to which the ID Token was issued, which is the requesting client.
        payloadClaims[JoseClaimNames.Payload.Azp] = openIdClient.ClientId;

        // nonce
        var nonce = tokenRequest.Nonce;
        if (!string.IsNullOrEmpty(nonce))
        {
            payloadClaims[JoseClaimNames.Payload.Nonce] = nonce;
        }

        // c_hash, at_hash, s_hash
        GenerateParameterHashes(
            tokenRequest.AuthorizationCode,
            tokenRequest.AccessToken,
            tokenRequest.State,
            payloadClaims,
            signingCredentials
        );

        // sid (session identifier)
        // https://openid.net/specs/openid-connect-rpinitiated-1_0.html#IDToken
        // Emitted from the server-side session established at interactive sign-in; it binds the ID token to the
        // session so RP-initiated and back-channel logout can target it. A non-interactive issuance has no session.
        var sessionId = tokenRequest.SubjectAuthentication?.SessionId;
        if (!string.IsNullOrEmpty(sessionId))
        {
            payloadClaims[JoseClaimNames.Payload.Sid] = sessionId;

            // Record that this client received an id token in the session so it is notified on back-channel logout.
            await SessionService.AddClientAsync(
                openIdContext,
                sessionId,
                openIdClient.ClientId,
                cancellationToken
            );
        }
    }

    private static void GenerateParameterHashes(
        string? authorizationCode,
        string? accessToken,
        string? state,
        IDictionary<string, object> payloadClaims,
        JoseSigningCredentials signingCredentials
    )
    {
        var hashFunction = signingCredentials.SignatureAlgorithm.GetTokenHashFunction(
            signingCredentials.SecretKey,
            out var hashSizeBytes
        );

        Span<byte> hashBuffer = stackalloc byte[hashSizeBytes];

        /*
            Specification from `c_hash` but also applies to `at_hash` and `s_hash`...

            Code hash value. Its value is the base64url encoding of the left-most half of the hash of the octets of the ASCII
            representation of the code value, where the hash algorithm used is the hash algorithm used in the alg Header
            Parameter of the ID Token's JOSE Header. For instance, if the alg is HS512, hash the code value with SHA-512, then
            take the left-most 256 bits and base64url encode them. The c_hash value is a case-sensitive string.
        */

        // c_hash
        if (!string.IsNullOrEmpty(authorizationCode))
        {
            payloadClaims[JoseClaimNames.Payload.CHash] = TokenHash.Compute(
                hashFunction,
                authorizationCode,
                hashBuffer
            );
        }

        // at_hash
        if (!string.IsNullOrEmpty(accessToken))
        {
            payloadClaims[JoseClaimNames.Payload.AtHash] = TokenHash.Compute(
                hashFunction,
                accessToken,
                hashBuffer
            );
        }

        // s_hash
        if (!string.IsNullOrEmpty(state))
        {
            payloadClaims[JoseClaimNames.Payload.SHash] = TokenHash.Compute(
                hashFunction,
                state,
                hashBuffer
            );
        }
    }
}
