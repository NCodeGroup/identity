// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.OpenId.Contexts;
using NCode.Identity.OpenId.Errors;
using NCode.Identity.OpenId.Persistence.DataContracts;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Identity.OpenId.Persistence.Tenants;
using NCode.Identity.OpenId.Settings;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.Protection;
using NCode.Jose.Secrets.Collections;

namespace NCode.Identity.OpenId.Authentication.ResourceServers;

/// <summary>
/// Provides the default implementation of <see cref="IResourceServerCredentialResolver"/>.
/// </summary>
internal class DefaultResourceServerCredentialResolver(
    IStoreManagerFactory storeManagerFactory,
    IAmbientTenantAccessor ambientTenantAccessor,
    IEffectiveSettingsResolver effectiveSettingsResolver,
    ISecretSerializer secretSerializer,
    ISecretProtectorProvider secretProtectorProvider,
    ISecretKeyCollectionProviderFactory secretKeyCollectionProviderFactory
) : IResourceServerCredentialResolver
{
    private IStoreManagerFactory StoreManagerFactory { get; } = storeManagerFactory;
    private IAmbientTenantAccessor AmbientTenantAccessor { get; } = ambientTenantAccessor;
    private IEffectiveSettingsResolver EffectiveSettingsResolver { get; } =
        effectiveSettingsResolver;
    private ISecretSerializer SecretSerializer { get; } = secretSerializer;
    private ISecretProtectorProvider SecretProtectorProvider { get; } = secretProtectorProvider;
    private ISecretKeyCollectionProviderFactory SecretKeyCollectionProviderFactory { get; } =
        secretKeyCollectionProviderFactory;

    /// <inheritdoc />
    public async ValueTask<ResourceServerCredentialResolution> ResolveAsync(
        OpenIdContext openIdContext,
        IReadOnlyCollection<string> effectiveScopes,
        IReadOnlyCollection<string> requestedResources,
        CancellationToken cancellationToken
    )
    {
        var hasRequestedResources = requestedResources.Count > 0;

        if (effectiveScopes.Count == 0)
        {
            // A resource was requested but no scope backs it, so no resource server can be targeted (RFC 8707).
            if (hasRequestedResources)
            {
                throw openIdContext
                    .ErrorFactory.InvalidTarget(
                        "The requested resource is not associated with any of the granted scopes."
                    )
                    .AsException();
            }

            return new ResourceServerCredentialResolution { ResourceServers = [] };
        }

        var openIdTenant = openIdContext.Tenant;

        var requestedScopes =
            effectiveScopes as IReadOnlySet<string>
            ?? effectiveScopes.ToHashSet(StringComparer.Ordinal);

        // Track which requested resources were satisfied so an unsatisfied one can be rejected as invalid_target.
        var unmatchedResources = hasRequestedResources
            ? new HashSet<string>(requestedResources, StringComparer.Ordinal)
            : null;

        // The OIDC runtime endpoints do not establish an ambient tenant scope, so set it explicitly here so the
        // persistence-layer tenant query filter applies to the resource-server reads (ADR-1018).
        using var tenantScope = AmbientTenantAccessor.BeginScope(openIdTenant.TenantId);

        await using var storeManager = await StoreManagerFactory.CreateAsync(cancellationToken);
        var resourceServerStore = storeManager.GetStore<IResourceServerStore>();

        // Keep the matches ordered by audience identifier for a stable `aud` ordering.
        var matches = new SortedList<string, PersistedResourceServer>(StringComparer.Ordinal);

        // The DBMS pre-filters to enabled resource servers owning one of the scopes (and, when resources were
        // requested, to those audiences); the exact case-sensitive matches are applied here (ADR-1080).
        var candidates = await resourceServerStore.FindEnabledByScopesAsync(
            effectiveScopes,
            hasRequestedResources ? requestedResources : null,
            cancellationToken
        );

        foreach (var resourceServer in candidates)
        {
            if (!resourceServer.Scopes.Any(scope => requestedScopes.Contains(scope.Value)))
            {
                continue;
            }

            // RFC 8707: when the client requested specific resources, only those resource servers are targeted.
            if (hasRequestedResources && !requestedResources.Contains(resourceServer.Identifier))
            {
                continue;
            }

            unmatchedResources?.Remove(resourceServer.Identifier);
            matches.Add(resourceServer.Identifier, resourceServer);
        }

        // A requested resource that matched no enabled, scope-owning resource server is rejected (RFC 8707).
        if (unmatchedResources is { Count: > 0 })
        {
            throw openIdContext
                .ErrorFactory.InvalidTarget(
                    "The requested resource is unknown, disabled, or not associated with any of the granted scopes."
                )
                .AsException();
        }

        // Every targeted resource server's settings bound the token, and its own keys decide whether it decrypts the
        // tokens issued for it, so both are materialized for each match. The key providers are owned by the resolution;
        // any already built are released if a later one cannot be.
        // See NCodeGroup/Jose ADR-1154: https://github.com/NCodeGroup/Jose/blob/v0.1.0/docs/decisions/1154-jwts-are-validated-only-as-signed-tokens-by-requirements-and-handlers-under-the-callers-stated-policy.md
        var resourceServers = new List<ResolvedResourceServer>(matches.Count);
        try
        {
            foreach (var resourceServer in matches.Values)
            {
                var owner = SecretOwner.ForTenant(openIdContext.Tenant.TenantId);
                var protector = await SecretProtectorProvider.GetProtectorForSecretsAsync(
                    owner,
                    resourceServer.Secrets.Value,
                    cancellationToken
                );

                var resolved = CreateResolvedResourceServer(
                    openIdContext,
                    resourceServer,
                    protector
                );
                resourceServers.Add(resolved);
            }
        }
        catch
        {
            foreach (var resourceServer in resourceServers)
            {
                await resourceServer.SecretsProvider.DisposeAsync();
            }

            throw;
        }

        return new ResourceServerCredentialResolution { ResourceServers = resourceServers };
    }

    /// <inheritdoc />
    public async ValueTask<ResourceServerCredentialResolution> ResolveByIdAsync(
        OpenIdContext openIdContext,
        string resourceServerId,
        CancellationToken cancellationToken
    )
    {
        // The OIDC runtime endpoints do not establish an ambient tenant scope, so set it explicitly here so the
        // persistence-layer tenant query filter applies to the resource-server read (ADR-1018).
        using var tenantScope = AmbientTenantAccessor.BeginScope(openIdContext.Tenant.TenantId);

        await using var storeManager = await StoreManagerFactory.CreateAsync(cancellationToken);
        var resourceServerStore = storeManager.GetStore<IResourceServerStore>();

        var resourceServer = await resourceServerStore.GetOrDefaultAsync(
            resourceServerId,
            cancellationToken
        );

        if (resourceServer is null || resourceServer.IsDisabled)
        {
            return new ResourceServerCredentialResolution { ResourceServers = [] };
        }

        var owner = SecretOwner.ForTenant(openIdContext.Tenant.TenantId);
        var protector = await SecretProtectorProvider.GetProtectorForSecretsAsync(
            owner,
            resourceServer.Secrets.Value,
            cancellationToken
        );

        var resolved = CreateResolvedResourceServer(openIdContext, resourceServer, protector);
        return new ResourceServerCredentialResolution { ResourceServers = [resolved] };
    }

    // A resource server's effective settings are the tenant's merged with its own, and its keys are its own secrets. Its
    // document is read like every scope's (ADR-1204), and it selects no profile.
    private ResolvedResourceServer CreateResolvedResourceServer(
        OpenIdContext openIdContext,
        PersistedResourceServer resourceServer,
        ISecretProtector protector
    )
    {
        var tenantEffectiveSettings = openIdContext.Tenant.SettingsProvider.Collection;

        var effectiveSettings = EffectiveSettingsResolver.Resolve(
            tenantEffectiveSettings,
            OpenIdSettingScopes.ResourceServer,
            resourceServer.Settings.Value
        );

        var secrets = SecretSerializer.DeserializeSecrets(protector, resourceServer.Secrets.Value);
        var secretsProvider = SecretKeyCollectionProviderFactory.CreateStatic(secrets);

        return new ResolvedResourceServer
        {
            ResourceServerId = resourceServer.ResourceServerId,
            Identifier = resourceServer.Identifier,
            Scopes = [.. resourceServer.Scopes.Select(scope => scope.Value)],
            IsSystem = resourceServer.IsSystem,
            EffectiveSettings = effectiveSettings,
            SecretsProvider = secretsProvider,
        };
    }
}
