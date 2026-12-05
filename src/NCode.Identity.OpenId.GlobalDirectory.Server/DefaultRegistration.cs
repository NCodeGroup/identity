// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NCode.Identity.AspNetCore;
using NCode.Identity.Json;
using NCode.Identity.OpenId.Client;
using NCode.Identity.OpenId.GlobalDirectory.Server.Options;
using NCode.Identity.OpenId.GlobalDirectory.Server.Stores;
using NCode.Identity.OpenId.GlobalDirectory.Server.Tokens;
using NCode.Identity.Persistence;
using NCode.Identity.Registration;
using NCode.Registration;

namespace NCode.Identity.OpenId.GlobalDirectory.Server;

/// <summary>
/// Provides extension methods to register the global directory server.
/// </summary>
[PublicAPI]
public static class DefaultRegistration
{
    /// <param name="builder">The <see cref="IServiceBuilder{T}"/> returned by <c>AddOpenIdClientLibrary</c>.</param>
    extension(IServiceBuilder<OpenIdClientLibrary> builder)
    {
        /// <summary>
        /// Registers the directory server's store as the <see cref="ITenantDirectory"/>, <see cref="ITeamDirectory"/>,
        /// <see cref="ICellDirectory"/>, <see cref="IPlatformDirectory"/> and
        /// <see cref="IReplicatedDocumentDirectory"/> that <see cref="DirectoryEndpoints"/> serves, registers the
        /// recorder of each cell's read of the change feed and the hosted service that deletes the expired tenant move
        /// offers every hour, and binds <see cref="DirectoryServerOptions"/> strictly from the <c>DirectoryServer</c>
        /// section, which must name the issuer, the control-plane cell and that cell's root tenant and is validated
        /// when the host starts. The host registers the
        /// <see cref="Microsoft.EntityFrameworkCore.IDbContextFactory{TContext}"/> of <see cref="DirectoryDbContext"/>,
        /// the OpenID client library, whose <c>IIssuerAccessTokenValidator</c> and key rings the directory's own tokens
        /// use, the JWT library, an <c>IExpiringKeySet</c> and an <c>IPublicJwksReader</c>. The directory issues and
        /// validates the bearer tokens itself. The host's <c>AllowedHosts</c> is validated when the host starts: it
        /// must list the deployment's host names and not be empty or contain <c>*</c>, unless
        /// <c>LocalDevelopment:Enabled</c> is true.
        /// </summary>
        /// <param name="configuration">
        /// The <see cref="IConfiguration"/> holding the <c>DirectoryServer</c> section.
        /// </param>
        /// <returns>The same <see cref="IServiceBuilder{T}"/> so that calls can be chained.</returns>
        public IServiceBuilder<OpenIdClientLibrary> AddOpenIdDirectoryServer(
            IConfiguration configuration
        )
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(configuration);

            var serviceCollection = builder.ServiceCollection;

            serviceCollection.AddHostFilteringValidation(configuration);

            var section = configuration.GetSection(DirectoryServerOptions.SectionName);
            serviceCollection
                .AddOptions<DirectoryServerOptions>()
                .Configure(options => section.BindStrictly(options))
                .ValidateOnStart();
            var optionsValidator = ServiceDescriptor.Singleton<
                IValidateOptions<DirectoryServerOptions>,
                DirectoryServerOptionsValidator
            >();
            serviceCollection.TryAddEnumerable(optionsValidator);

            serviceCollection.TryAddSingleton(TimeProvider.System);
            serviceCollection.TryAddSingleton<DirectoryAnchorState>();
            var anchorInitializer = ServiceDescriptor.Singleton<
                IHostedService,
                DirectoryAnchorInitializer
            >();
            serviceCollection.TryAddEnumerable(anchorInitializer);
            serviceCollection
                .AddHealthChecks()
                .AddCheck<DirectoryAnchorHealthCheck>(
                    DirectoryAnchorHealthCheck.Name,
                    tags: [HealthCheckTags.Readiness]
                );
            serviceCollection.AddPersistedPayloadSerializer();
            serviceCollection.AddSurrogateKeyGenerator();
            serviceCollection.TryAddSingleton<DefaultDirectoryStore>();
            serviceCollection.TryAddSingleton<DirectoryTokenIssuer>();
            serviceCollection.TryAddSingleton<DirectoryClientAssertionValidator>();
            serviceCollection.TryAddSingleton<ITenantDirectory>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<IDirectoryTenantWriter>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<IDirectoryTeamWriter>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<ITeamDirectory>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<ICellDirectory>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<ICellClientKeyStore>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<ICellFeedReadRecorder, DefaultCellFeedReadRecorder>();
            serviceCollection.TryAddSingleton<IPlatformDirectory>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<IReplicatedDocumentDirectory>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            serviceCollection.TryAddSingleton<ITenantMoveOfferPruner>(serviceProvider =>
                serviceProvider.GetRequiredService<DefaultDirectoryStore>()
            );
            var moveOfferPruneService = ServiceDescriptor.Singleton<
                IHostedService,
                TenantMoveOfferPruneService
            >();
            serviceCollection.TryAddEnumerable(moveOfferPruneService);

            return builder;
        }
    }
}
