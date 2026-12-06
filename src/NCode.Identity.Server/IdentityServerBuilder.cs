// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NCode.Identity.Claims;
using NCode.Identity.Cryptography;
using NCode.Identity.Dispatch;
using NCode.Identity.Events;
using NCode.Identity.Mail;
using NCode.Identity.OpenId;
using NCode.Identity.OpenId.Authentication;
using NCode.Identity.OpenId.Client;
using NCode.Identity.OpenId.Management;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Server.DevelopmentEnvironment.OpenApi;
using NCode.Identity.Server.OpenApi;
using NCode.Identity.Settings;
using NCode.Identity.SharedState;
using NCode.Jose;
using NCode.Jose.Secrets;
using NCode.Jwt;
using NCode.Registration;

namespace NCode.Identity.Server;

/// <summary>
/// Provides the default implementation of <see cref="IIdentityServerBuilder"/>.
/// </summary>
internal sealed class IdentityServerBuilder : IIdentityServerBuilder
{
    /// <inheritdoc />
    public IServiceCollection ServiceCollection { get; }

    /// <inheritdoc />
    public IDataProtectionBuilder DataProtectionBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<SharedStateLibrary> SharedStateLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<MailLibrary> MailLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<SecretsLibrary> SecretsLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<SecretPersistenceLibrary> SecretPersistenceLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<JoseLibrary> JoseLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<JwtLibrary> JwtLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<OpenIdClientLibrary> OpenIdClientLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<SettingsLibrary> SettingsLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<ClaimsLibrary> ClaimsLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<CryptographyLibrary> CryptographyLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<OpenIdCoreLibrary> OpenIdCoreLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<OpenIdAuthenticationLibrary> OpenIdAuthenticationLibraryBuilder { get; }

    /// <inheritdoc />
    public IServiceBuilder<OpenIdManagementLibrary> OpenIdManagementLibraryBuilder { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityServerBuilder"/> class.
    /// </summary>
    /// <param name="serviceCollection">The <see cref="IServiceCollection"/> to add services to.</param>
    public IdentityServerBuilder(IServiceCollection serviceCollection)
    {
        ServiceCollection = serviceCollection;
        serviceCollection.AddRegistrationMarker<IdentityServer>();

        serviceCollection.AddEventServices();

        // The in-process, self-scheduling job dispatcher is the default adapter; a host swaps in a durable or
        // distributed backend (outbox, broker, scheduler cluster) by registering its own IJobDispatcher first.
        serviceCollection.AddDispatchServices().AddInProcessJobDispatcher();

        // Mail is queued through the job dispatcher; the host registers the transport that delivers it (ADR-1532).
        MailLibraryBuilder = serviceCollection.AddMailServices();

        // The in-process expiring key, counter and value sets are the default shared-state adapters, correct for a
        // single replica; a deployment that runs several replicas swaps in shared adapters (AddValkey) on
        // SharedStateLibraryBuilder, which replaces all three. The in-process replica broadcaster is also a default,
        // correct for a single replica, which AddValkey replaces.
        SharedStateLibraryBuilder = serviceCollection
            .AddSharedStateServices()
            .AddInProcessExpiringKeySet()
            .AddInProcessExpiringCounterSet()
            .AddInProcessExpiringValueSet()
            .AddInProcessReplicaBroadcaster();

        DataProtectionBuilder = serviceCollection.AddDataProtection();
        SecretsLibraryBuilder = serviceCollection.AddSecretsLibrary();
        SecretPersistenceLibraryBuilder = SecretsLibraryBuilder.AddPersistenceLibrary();

        JoseLibraryBuilder = SecretsLibraryBuilder.AddJoseLibrary();
        JwtLibraryBuilder = JoseLibraryBuilder.AddJwtLibrary();
        OpenIdClientLibraryBuilder = JwtLibraryBuilder.AddOpenIdClientLibrary();

        SettingsLibraryBuilder = serviceCollection.AddSettingsLibrary();
        ClaimsLibraryBuilder = serviceCollection.AddClaimsLibrary();
        CryptographyLibraryBuilder = serviceCollection.AddCryptographyLibrary();

        OpenIdCoreLibraryBuilder = SettingsLibraryBuilder.AddOpenIdCoreLibrary(
            ClaimsLibraryBuilder,
            CryptographyLibraryBuilder
        );
        OpenIdAuthenticationLibraryBuilder =
            OpenIdCoreLibraryBuilder.AddOpenIdAuthenticationLibrary(JoseLibraryBuilder);
        OpenIdManagementLibraryBuilder = OpenIdCoreLibraryBuilder.AddOpenIdManagementLibrary();

        // Every configuration seeder checks the clients it creates with this validator before it stores them.
        serviceCollection.TryAddSingleton<SeededClientValidator>();

        // Every configuration seeder checks the password of an account it creates with this validator before it stores
        // it.
        serviceCollection.TryAddSingleton<SeededLocalAccountValidator>();

        var apiReferenceOptionsValidator = ServiceDescriptor.Singleton<
            IValidateOptions<IdentityServerApiReferenceOptions>,
            IdentityServerApiReferenceOptionsValidator
        >();
        serviceCollection.TryAddEnumerable(apiReferenceOptionsValidator);

        // The OpenAPI document describes this server's own endpoints, so the composition root owns its
        // registration and grouping rather than leaving each host to re-wire it.
        serviceCollection.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<TagGroupsDocumentTransformer>();
            options.AddDocumentTransformer<SecuritySchemeDocumentTransformer>();
            options.AddDocumentTransformer<TokenEndpointExamplesDocumentTransformer>();
            options.AddDocumentTransformer<BootstrapTokenExampleDocumentTransformer>();
            options.AddSchemaTransformer<RevealedSecretSchemaTransformer>();
            options.CreateSchemaReferenceId =
                RevealedSecretSchemaTransformer.CreateSchemaReferenceId;
        });
    }

    /// <inheritdoc />
    public IServiceBuilder<TNewMarker> NewBuilder<TNewMarker>()
        where TNewMarker : IRegistrationMarker<TNewMarker>, new() =>
        ServiceCollection.NewBuilder<TNewMarker>();
}
