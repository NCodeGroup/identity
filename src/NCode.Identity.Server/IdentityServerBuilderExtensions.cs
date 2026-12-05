// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Frozen;
using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NCode.Identity.Dispatch.Options;
using NCode.Identity.OpenId;
using NCode.Identity.OpenId.Authentication.Admission;
using NCode.Identity.OpenId.Authentication.Auditing;
using NCode.Identity.OpenId.Authentication.ClientCertificates;
using NCode.Identity.OpenId.Authentication.OutboundHttp;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Authentication.Usage;
using NCode.Identity.OpenId.Client.KeyRings;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Setup;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Registration;
using NCode.Identity.Registration.AspNetCore;
using NCode.Identity.Secrets.Options;
using NCode.Identity.Secrets.Persistence.Options;
using NCode.Identity.Server.Cells;
using NCode.Identity.Server.Frontend;
using NCode.Identity.Server.SecretProtection;
using NCode.Identity.SharedState.Options;

namespace NCode.Identity.Server;

/// <summary>
/// Provides extension methods for <see cref="IIdentityServerBuilder"/>.
/// </summary>
[PublicAPI]
public static class IdentityServerBuilderExtensions
{
    private const string TenantResolutionSubsection = "TenantResolution";
    private const string MutualTlsSubsection = "MutualTls";

    // Every subsection of the OpenID configuration section, each bound to exactly one options type below.
    private static FrozenSet<string> OpenIdSubsections { get; } =
        FrozenSet.Create(
            StringComparer.OrdinalIgnoreCase,
            nameof(OpenIdOptions.Platform),
            nameof(OpenIdOptions.Tenant),
            nameof(OpenIdOptions.Team),
            TenantResolutionSubsection,
            MutualTlsSubsection,
            ClientCertificateRevocationOptions.SectionName,
            OutboundHttpOptions.SectionName,
            GrantRetentionOptions.SectionName,
            TenantUsageOptions.SectionName,
            AuditRecordOptions.SectionName,
            EndedSessionTerminationOptions.SectionName,
            InProcessJobDispatcherOptions.SectionName,
            AdmissionOptions.SectionName
        );

    private static void ThrowOnUnknownSubsection(IConfigurationSection openIdSection)
    {
        var unknownPaths = openIdSection
            .GetChildren()
            .Where(child => !OpenIdSubsections.Contains(child.Key))
            .Select(child => $"'{child.Path}'")
            .ToList();

        if (unknownPaths.Count == 0)
            return;

        var unknownPathsText = string.Join(", ", unknownPaths);
        var orderedSubsections = OpenIdSubsections.Order(StringComparer.Ordinal);
        var subsectionsText = string.Join(", ", orderedSubsections);
        throw new InvalidOperationException(
            $"The configuration section '{openIdSection.Path}' contains unrecognized key(s): "
                + $"{unknownPathsText}. Its recognized subsections are "
                + $"{subsectionsText}."
        );
    }

    /// <param name="builder">The <see cref="IIdentityServerBuilder"/> to configure.</param>
    extension(IIdentityServerBuilder builder)
    {
        /// <summary>
        /// Binds the server's options from configuration, so a host does not have to repeat the binding boilerplate.
        /// The OpenID configuration section (<see cref="OpenIdOptions.DefaultSectionName"/> unless
        /// <paramref name="sectionName"/> names another) holds thirteen subsections, each bound to one options type:
        /// <list type="bullet">
        /// <item><description><c>Platform</c> — <see cref="OpenIdPlatformOptions"/>, including the platform's
        /// <c>Settings</c>.</description></item>
        /// <item><description><c>Tenant</c> — <see cref="OpenIdTenantOptions"/>: how a resolved tenant is
        /// materialized and cached, and which keys every tenant is provisioned with.</description></item>
        /// <item><description><c>Team</c> — <see cref="OpenIdTeamOptions"/>: how a team is materialized and cached, and
        /// how long one replica holds the right to reconcile a team's settings.</description></item>
        /// <item><description><c>TenantResolution</c> —<see cref="TenantResolutionOptions"/>: which tenant a request
        /// selects, and the route the tenant is served under.</description></item>
        /// <item><description><c>MutualTls</c> — <see cref="MutualTlsForwardingOptions"/>: how a forwarded mutual-TLS
        /// client certificate is read.</description></item>
        /// <item><description><c>ClientCertificateRevocation</c> — <see cref="ClientCertificateRevocationOptions"/>: which
        /// sources of revocation information a mutual-TLS client certificate is checked against and in what order, and
        /// how the OCSP responses and revocation lists it names are retrieved and cached.</description></item>
        /// <item><description><c>OutboundHttp</c> — <see cref="OutboundHttpOptions"/>: how long a call to a
        /// caller-supplied URL may take, how often it is retried, and how long a failed <c>jwks_uri</c> fetch is
        /// remembered.</description></item>
        /// <item><description><c>GrantRetention</c> — <see cref="GrantRetentionOptions"/>: how long ended grants are
        /// kept and how often they are removed.</description></item>
        /// <item><description><c>TenantUsage</c> — <see cref="TenantUsageOptions"/>: how often each replica adds its
        /// usage to the ledger and how long the ledger keeps it.</description></item>
        /// <item><description><c>Admission</c> — <see cref="AdmissionOptions"/>: the most metered protocol requests one
        /// replica serves at once, and how long a shed request's caller waits.</description></item>
        /// <item><description><c>AuditRecords</c> — <see cref="AuditRecordOptions"/>: whether audit records are kept in
        /// the audit store, how often each replica writes them, how long the store keeps them and how often each
        /// replica removes the older ones.</description></item>
        /// <item><description><c>EndedSessionTermination</c> — <see cref="EndedSessionTerminationOptions"/>: how often
        /// the sessions that ended while unused are terminated.</description></item>
        /// <item><description><c>InProcessJobDispatcher</c> — <see cref="InProcessJobDispatcherOptions"/>: how many
        /// jobs the in-process dispatcher queues and runs at once, and what a dispatch does when the queue is
        /// full.</description></item>
        /// </list>
        /// The top-level <c>SecretProtection</c> section binds <see cref="SecretProtectionOptions"/>: it names the root
        /// key provider that protects the stored secrets and the Data Protection key ring at rest. The top-level
        /// <c>ApiReference</c> section binds <see cref="IdentityServerApiReferenceOptions"/>, which decide whether the
        /// OpenAPI document and the API reference page are served. The top-level <c>Cell</c> section binds
        /// <see cref="CellOptions"/>, which name the cell this host runs, its region and its kind. The cell's name
        /// becomes the <see cref="SharedStateOptions.Deployment"/> that a shared-state adapter puts in every key, and
        /// its cloud regions the <see cref="KeyResidencyOptions.CloudRegions"/> that a key management service adapter
        /// keeps its keys in. The top-level <c>KeyRings</c> section holds the named key rings that the OpenID client
        /// library loads, and the top-level <c>Directory</c> section (<see cref="DirectoryClientOptions"/>) selects the
        /// remote global directory: a host whose <c>Directory:Url</c> is set reads the directory with its client
        /// <c>Directory:ClientId</c> and the key ring <c>Directory:KeyRing</c>, and a host without it keeps the local
        /// directory. It registers the AWS KMS, Azure Key Vault and Google Cloud KMS key wrappers, and each one's
        /// remote key provider whose <c>SecretProtection:RemoteKeyProviders:&lt;Vendor&gt;</c> section exists.
        /// </summary>
        /// <remarks>
        /// Binding is strict and checked when the host starts: a key that maps to no option — a misspelling, or a
        /// setting placed in the wrong subsection — stops the host with an error naming the key, rather than leaving
        /// the option at its default without any sign that the setting was ignored. The <c>SecretProtection</c>
        /// section is also checked immediately: a direct child other than <c>RootKeyProvider</c>, <c>Recovery</c>,
        /// <c>MasterKeys</c>, <c>OwnerRootKeys</c>, <c>RemoteKeys</c>, <c>RootKeyProviders</c> and
        /// <c>RemoteKeyProviders</c> stops the host during composition. An unset or blank
        /// <c>SecretProtection:RootKeyProvider</c> stops the host when it starts: no root key provider is selected by
        /// default.
        /// </remarks>
        /// <param name="configuration">The <see cref="IConfiguration"/> to bind the options from.</param>
        /// <param name="sectionName">The configuration section name that holds the OpenID options, or <c>null</c> to use
        /// <see cref="OpenIdOptions.DefaultSectionName"/>.</param>
        /// <returns>The same <see cref="IIdentityServerBuilder"/> instance for method chaining.</returns>
        /// <exception cref="InvalidOperationException">The <c>SecretProtection</c> section has a direct child other
        /// than <c>RootKeyProvider</c>, <c>Recovery</c>, <c>MasterKeys</c>, <c>OwnerRootKeys</c>,
        /// <c>RemoteKeys</c>, <c>RootKeyProviders</c> and <c>RemoteKeyProviders</c>.</exception>
        public IIdentityServerBuilder AddConfiguration(
            IConfiguration configuration,
            string? sectionName = null
        )
        {
            ArgumentNullException.ThrowIfNull(configuration);

            var resolvedSectionName = string.IsNullOrEmpty(sectionName)
                ? OpenIdOptions.DefaultSectionName
                : sectionName;

            var openIdSection = configuration.GetSection(resolvedSectionName);
            var platformSection = openIdSection.GetSection(nameof(OpenIdOptions.Platform));
            var platformSettingsSection = platformSection.GetSection(
                nameof(OpenIdPlatformOptions.Settings)
            );
            var tenantSection = openIdSection.GetSection(nameof(OpenIdOptions.Tenant));
            var teamSection = openIdSection.GetSection(nameof(OpenIdOptions.Team));
            var tenantResolutionSection = openIdSection.GetSection(TenantResolutionSubsection);
            var mutualTlsSection = openIdSection.GetSection(MutualTlsSubsection);
            var clientCertificateRevocationSection = openIdSection.GetSection(
                ClientCertificateRevocationOptions.SectionName
            );
            var outboundHttpSection = openIdSection.GetSection(OutboundHttpOptions.SectionName);
            var grantRetentionSection = openIdSection.GetSection(GrantRetentionOptions.SectionName);
            var tenantUsageSection = openIdSection.GetSection(TenantUsageOptions.SectionName);
            var admissionSection = openIdSection.GetSection(AdmissionOptions.SectionName);
            var auditRecordsSection = openIdSection.GetSection(AuditRecordOptions.SectionName);
            var endedSessionTerminationSection = openIdSection.GetSection(
                EndedSessionTerminationOptions.SectionName
            );
            var inProcessJobDispatcherSection = openIdSection.GetSection(
                InProcessJobDispatcherOptions.SectionName
            );
            var apiReferenceSection = configuration.GetSection(
                IdentityServerApiReferenceOptions.DefaultSectionName
            );
            var cellSection = configuration.GetSection(CellOptions.SectionName);

            var serviceCollection = builder.ServiceCollection;

            // ValidateOnStart materializes each options instance as the host starts, so a strict-binding failure stops
            // the host before it accepts traffic rather than on the first request that reads the option (ADR-1137).
            serviceCollection
                .AddOptions<OpenIdOptions>()
                .Configure(options =>
                {
                    ThrowOnUnknownSubsection(openIdSection);
                    platformSection.BindStrictly(options.Platform);
                    tenantSection.BindStrictly(options.Tenant);
                    teamSection.BindStrictly(options.Team);

                    // The binder only assigns the settings section when the platform section has keys; assign it
                    // regardless so settings added by a later configuration reload are still observed.
                    options.Platform.Settings ??= platformSettingsSection;
                })
                .ValidateOnStart();

            serviceCollection
                .AddOptions<TenantResolutionOptions>()
                .Configure(options => tenantResolutionSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<MutualTlsForwardingOptions>()
                .Configure(options => mutualTlsSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<ClientCertificateRevocationOptions>()
                .Configure(options => clientCertificateRevocationSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<OutboundHttpOptions>()
                .Configure(options => outboundHttpSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<GrantRetentionOptions>()
                .Configure(options => grantRetentionSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<TenantUsageOptions>()
                .Configure(options => tenantUsageSection.BindStrictly(options))
                .ValidateOnStart();

            // See ADR-1523.
            serviceCollection
                .AddOptions<AdmissionOptions>()
                .Configure(options => admissionSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<AuditRecordOptions>()
                .Configure(options => auditRecordsSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<EndedSessionTerminationOptions>()
                .Configure(options => endedSessionTerminationSection.BindStrictly(options))
                .ValidateOnStart();

            // See ADR-1242.
            serviceCollection
                .AddOptions<InProcessJobDispatcherOptions>()
                .Configure(options => inProcessJobDispatcherSection.BindStrictly(options))
                .ValidateOnStart();

            serviceCollection
                .AddOptions<IdentityServerApiReferenceOptions>()
                .Configure(options => apiReferenceSection.BindStrictly(options))
                .ValidateOnStart();

            // The cell names itself, its region and its kind, and a cell that is not the control plane names the
            // control plane's issuer.
            serviceCollection
                .AddOptions<CellOptions>()
                .Configure(options => cellSection.BindStrictly(options))
                .ValidateOnStart();

            var cellOptionsValidator = ServiceDescriptor.Singleton<
                IValidateOptions<CellOptions>,
                CellOptionsValidator
            >();
            serviceCollection.TryAddEnumerable(cellOptionsValidator);

            // The cell's name is the tag of the keys the server creates in a key management service, so the sweep of
            // one cell never destroys the keys of another (ADR-1478).
            var remoteKeyPostConfigure = ServiceDescriptor.Singleton<
                IPostConfigureOptions<SecretProtectionOptions>,
                CellRemoteKeyOptionsSetup
            >();
            serviceCollection.TryAddEnumerable(remoteKeyPostConfigure);
            var remoteKeyValidator = ServiceDescriptor.Singleton<
                IValidateOptions<SecretProtectionOptions>,
                CellRemoteKeyOptionsSetup
            >();
            serviceCollection.TryAddEnumerable(remoteKeyValidator);

            // The shared-state adapters keep the cell's state apart from the other cells on their server, and the
            // key management service adapters keep its keys in its cloud regions; the adapters know no cell
            // (ADR-1164, ADR-1235).
            var sharedStatePostConfigure = ServiceDescriptor.Singleton<
                IPostConfigureOptions<SharedStateOptions>,
                CellScopeOptionsSetup
            >();
            serviceCollection.TryAddEnumerable(sharedStatePostConfigure);
            var keyResidencyPostConfigure = ServiceDescriptor.Singleton<
                IPostConfigureOptions<KeyResidencyOptions>,
                CellScopeOptionsSetup
            >();
            serviceCollection.TryAddEnumerable(keyResidencyPostConfigure);

            // Setup lists the API reference among the instance's addresses when the host serves it.
            serviceCollection
                .AddOptions<SetupInstanceLinksOptions>()
                .Configure<IOptions<IdentityServerApiReferenceOptions>>(
                    (links, apiReference) =>
                        links.ApiReferencePath = apiReference.Value.PageEnabled
                            ? IdentityServerApiReferenceOptions.PagePath
                            : null
                );

            // Stored secrets and the Data Protection key ring are protected under a root key held outside the database (ADR-1235).
            SecretProtectionRegistration.AddSecretProtection(builder, configuration);

            // The key management services wrap the root key and hold remote keys, each when configured (ADR-1542).
            KeyManagementServiceRegistration.AddKeyManagementServices(builder, configuration);

            // The client library loads the named key rings, and the directory client reads the global directory with
            // one of them when Directory:Url is set.
            builder.OpenIdClientLibraryBuilder.AddOpenIdClientKeyRings(configuration);
            builder.OpenIdClientLibraryBuilder.AddOpenIdDirectoryClient(configuration);

            return builder;
        }

        /// <summary>
        /// Binds the <see cref="FrontendBootstrapOptions"/> that back the frontend runtime bootstrap document
        /// from the specified <paramref name="configuration"/> section, optionally applies a code-first
        /// override, and registers the endpoint that publishes the document so the host's single
        /// <c>MapEndpointGroups</c> call maps it alongside every other endpoint. The tier-agnostic frontend bundles
        /// fetch this document from the serving host at boot to discover their deployment coordinates (API base,
        /// issuer, client id, scopes, feature flags, branding); when the issuer is left unconfigured the published
        /// document carries the issuer of the tenant that serves the surface, and when the API base is left
        /// unconfigured it carries the host's root-relative path base, never the request's origin, so a host needs no
        /// configuration.
        /// </summary>
        /// <remarks>
        /// Binding is strict and checked when the host starts: a key that maps to no option stops the host with an
        /// error naming the key.
        /// </remarks>
        /// <param name="configuration">The <see cref="IConfiguration"/> to bind the options from.</param>
        /// <param name="sectionName">The configuration section name that holds the options, or <c>null</c> to use
        /// <see cref="FrontendBootstrapOptions.DefaultSectionName"/>.</param>
        /// <param name="configureOptions">An optional callback to further configure the options after binding.</param>
        /// <returns>The same <see cref="IIdentityServerBuilder"/> instance for method chaining.</returns>
        public IIdentityServerBuilder AddFrontendBootstrap(
            IConfiguration configuration,
            string? sectionName = null,
            Action<FrontendBootstrapOptions>? configureOptions = null
        )
        {
            var resolvedSectionName = string.IsNullOrEmpty(sectionName)
                ? FrontendBootstrapOptions.DefaultSectionName
                : sectionName;

            var section = configuration.GetSection(resolvedSectionName);

            var serviceCollection = builder.ServiceCollection;

            serviceCollection
                .AddOptions<FrontendBootstrapOptions>()
                .Configure(options => section.BindStrictly(options))
                .ValidateOnStart();

            if (configureOptions is not null)
            {
                serviceCollection.Configure(configureOptions);
            }

            serviceCollection.TryAddScoped<FrontendIssuerResolver>();

            builder.AddEndpointProvider<FrontendBootstrapEndpointProvider>();

            return builder;
        }
    }
}
