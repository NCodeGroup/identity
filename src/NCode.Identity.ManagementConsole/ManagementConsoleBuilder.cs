// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NCode.Identity.AspNetCore;
using NCode.Identity.Bff.Options;
using NCode.Identity.Bff.Server;
using NCode.Identity.ManagementConsole.Options;
using NCode.Identity.Registration;

namespace NCode.Identity.ManagementConsole;

/// <summary>
/// Provides the default implementation of <see cref="IManagementConsoleBuilder"/>: the composition root that composes
/// the BFF and adds the services that serve the management console.
/// </summary>
internal sealed class ManagementConsoleBuilder : IManagementConsoleBuilder
{
    /// <inheritdoc />
    public IServiceCollection ServiceCollection { get; }

    /// <inheritdoc />
    public IIdentityBffBuilder IdentityBffBuilder { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ManagementConsoleBuilder"/> class.
    /// </summary>
    /// <param name="serviceCollection">The <see cref="IServiceCollection"/> to add services to.</param>
    /// <param name="configuration">
    /// The configuration whose <c>Bff</c> section configures the BFF and whose <c>ManagementConsole</c> section
    /// configures the console.
    /// </param>
    public ManagementConsoleBuilder(
        IServiceCollection serviceCollection,
        IConfiguration configuration
    )
    {
        ServiceCollection = serviceCollection;
        serviceCollection.AddRegistrationMarker<ManagementConsole>();

        IdentityBffBuilder = serviceCollection.AddIdentityBff(configuration);

        var section = configuration.GetSection(ManagementConsoleDefaults.ConfigurationSectionName);

        // ValidateOnStart materializes the options as the host starts, so a strict-binding failure stops the host
        // before it accepts traffic (ADR-1137).
        serviceCollection
            .AddOptions<ManagementConsoleOptions>()
            .Configure(options => section.BindStrictly(options))
            .ValidateOnStart();

        var validatorDescriptor = ServiceDescriptor.Singleton<
            IValidateOptions<ManagementConsoleOptions>,
            ManagementConsoleOptionsValidator
        >();
        serviceCollection.TryAddEnumerable(validatorDescriptor);
        var frontendValidatorDescriptor = ServiceDescriptor.Singleton<
            IValidateOptions<BffOptions>,
            ManagementConsoleFrontendValidator
        >();
        serviceCollection.TryAddEnumerable(frontendValidatorDescriptor);

        serviceCollection.TryAddSingleton<SinglePageBundle<ManagementConsolePage>>(CreateBundle);
        serviceCollection.TryAddSingleton<ManagementConsoleBootstrapHandler>();
        serviceCollection.TryAddSingleton<ManagementConsolePageHandler>();
    }

    /// <inheritdoc />
    public IServiceBuilder<TNewMarker> NewBuilder<TNewMarker>()
        where TNewMarker : IRegistrationMarker<TNewMarker>, new() =>
        ServiceCollection.NewBuilder<TNewMarker>();

    /// <summary>
    /// Creates the console's single-page bundle from the configured bundle root, resolved against the host's content
    /// root.
    /// </summary>
    /// <param name="serviceProvider">The <see cref="IServiceProvider"/> that supplies the options and the host environment.</param>
    /// <returns>The <see cref="SinglePageBundle{TIndex}"/> for the console.</returns>
    private static SinglePageBundle<ManagementConsolePage> CreateBundle(
        IServiceProvider serviceProvider
    )
    {
        var bundleRootPath = serviceProvider
            .GetRequiredService<IOptions<ManagementConsoleOptions>>()
            .Value.BundleRootPath;
        var environment = serviceProvider.GetRequiredService<IHostEnvironment>();

        var rootPath = string.IsNullOrWhiteSpace(bundleRootPath)
            ? null
            : Path.GetFullPath(bundleRootPath, environment.ContentRootPath);

        return new SinglePageBundle<ManagementConsolePage>(
            rootPath,
            static html => new ManagementConsolePage(html)
        );
    }
}
