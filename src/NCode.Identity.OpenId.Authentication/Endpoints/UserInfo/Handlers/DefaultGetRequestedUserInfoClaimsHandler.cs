// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Claims;
using NCode.Identity.OpenId.Authentication.Endpoints.Authorization.Messages;
using NCode.Identity.OpenId.Authentication.Endpoints.UserInfo.Commands;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Jose;
using NCode.Mediator;

namespace NCode.Identity.OpenId.Authentication.Endpoints.UserInfo.Handlers;

/// <summary>
/// Provides a handler for <see cref="GetUserInfoClaimsCommand"/> that honors the UserInfo claims requested via the
/// OpenID Connect <c>claims</c> request parameter. Those claims were persisted at access-token issuance as a
/// grant keyed by the token's <c>jti</c>; this handler resolves that grant and copies each requested claim from the
/// authenticated subject when present, additive to the scope-driven claims. <c>value</c>/<c>values</c> are advisory and
/// <c>essential</c> is best-effort, so a requested claim the subject does not carry is simply omitted.
/// </summary>
internal class DefaultGetRequestedUserInfoClaimsHandler(
    IPersistedGrantService persistedGrantService
) : ICommandHandler<GetUserInfoClaimsCommand>, ISupportMediatorPriority
{
    private IPersistedGrantService PersistedGrantService { get; } = persistedGrantService;

    /// <inheritdoc />
    public int MediatorPriority => DefaultMediatorPriorities.Low;

    /// <inheritdoc />
    public async ValueTask HandleAsync(
        GetUserInfoClaimsCommand command,
        CancellationToken cancellationToken
    )
    {
        var (openIdContext, subjectAuthentication, claims) = command;

        var subject = subjectAuthentication.Subject;
        var jti = subject.FindFirstValue(JoseClaimNames.Payload.Jti);
        if (string.IsNullOrEmpty(jti))
        {
            return;
        }

        var tenantId = openIdContext.Tenant.TenantId;
        var grantId = PersistedGrantService.CreateGrantId(
            tenantId,
            OpenIdConstants.PersistedGrantTypes.UserInfoClaims,
            jti
        );

        var grant = await PersistedGrantService.GetOrDefaultAsync<IRequestClaims>(
            openIdContext,
            grantId,
            cancellationToken
        );

        var requested = grant?.Payload.UserInfo;
        if (requested is null)
        {
            return;
        }

        foreach (var claimType in requested.Keys)
        {
            // do not override a claim another enricher already supplied (for example, from a user store)
            if (claims.ContainsKey(claimType))
            {
                continue;
            }

            var values = subject.FindAll(claimType).Select(claim => claim.Value).ToList();
            if (values.Count == 1)
            {
                claims[claimType] = values[0];
            }
            else if (values.Count > 1)
            {
                claims[claimType] = values;
            }
        }
    }
}
