// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NCode.Identity.Registration;
using NCode.Identity.Secrets.AwsKms.Facades;
using NCode.Identity.Secrets.AwsKms.Options;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Identity.Secrets.Persistence;
using NCode.Jose.Secrets.AwsKms.Facades;
using NCode.Jose.Secrets.AwsKms.Options;

namespace NCode.Identity.Secrets.AwsKms;

/// <summary>
/// Provides opt-in extension methods that register the AWS Key Management Service key wrapper on the
/// secret-persistence-library builder.
/// </summary>
[PublicAPI]
public static class DefaultRegistration
{
    /// <param name="builder">The secret-persistence-library builder returned by <c>AddPersistenceLibrary</c>.</param>
    extension(IServiceBuilder<SecretPersistenceLibrary> builder)
    {
        /// <summary>
        /// Registers the AWS Key Management Service <see cref="IKeyWrapper"/>, which a deployment selects as its root
        /// key wrapper with <c>SecretProtection:RootKeyProvider</c> = <c>aws-kms</c>, and which wraps master keys with
        /// a symmetric encryption key that never leaves the service. The
        /// <c>SecretProtection:RootKeyProviders:AwsKms</c> section binds <see cref="AwsKmsKeyWrapperOptions"/>
        /// strictly. The provider stays inert until the <c>SecretProtection:RootKeyProvider</c> setting selects
        /// <c>aws-kms</c>, and no client is created before the first key is wrapped or unwrapped. Credentials come from
        /// the default credential chain of the AWS SDK, never from configuration. It also limits the remote key
        /// provider of <c>NCode.Jose.Secrets.AwsKms</c> to the key residency.
        /// </summary>
        /// <param name="configuration">The <see cref="IConfiguration"/> holding the <c>SecretProtection:RootKeyProviders:AwsKms</c> section.</param>
        /// <returns>The same <see cref="IServiceBuilder{T}"/> so that calls can be chained.</returns>
        [PublicAPI]
        public IServiceBuilder<SecretPersistenceLibrary> AddAwsKmsKeyWrapper(
            IConfiguration configuration
        )
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(configuration);

            var serviceCollection = builder.ServiceCollection;

            serviceCollection
                .AddOptions<AwsKmsKeyWrapperOptions>()
                .Configure(options =>
                    configuration
                        .GetSection(AwsKmsKeyWrapperOptions.DefaultSectionName)
                        .BindStrictly(options)
                )
                .ValidateOnStart();

            // A key that a caller names stays in the cloud regions the composition names for the deployment's keys.
            var residencyDescriptor = ServiceDescriptor.Singleton<
                IPostConfigureOptions<AwsKmsKeyWrapperOptions>,
                AwsKmsKeyResidencyOptionsSetup
            >();
            serviceCollection.TryAddEnumerable(residencyDescriptor);

            // The provider creates keys only in the cloud regions the composition names for the deployment's keys.
            var providerResidencyDescriptor = ServiceDescriptor.Singleton<
                IPostConfigureOptions<AwsKmsRemoteKeyProviderOptions>,
                AwsKmsKeyResidencyOptionsSetup
            >();
            serviceCollection.TryAddEnumerable(providerResidencyDescriptor);

            serviceCollection.TryAddSingleton(TimeProvider.System);
            serviceCollection.TryAddSingleton<IAwsKmsClientFactory, DefaultAwsKmsClientFactory>();
            serviceCollection.TryAddSingleton<
                IAwsKmsKeyAccessClientFactory,
                DefaultAwsKmsKeyAccessClientFactory
            >();

            var keyWrapperDescriptor = ServiceDescriptor.Singleton<IKeyWrapper, AwsKmsKeyWrapper>();
            serviceCollection.TryAddEnumerable(keyWrapperDescriptor);

            return builder;
        }
    }
}
