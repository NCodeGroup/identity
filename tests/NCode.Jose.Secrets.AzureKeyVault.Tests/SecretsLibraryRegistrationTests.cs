// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NCode.Identity.Registration;
using NCode.Identity.Secrets.AzureKeyVault.Facades;
using NCode.Identity.Secrets.AzureKeyVault.Options;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.RemoteKeys;
using Xunit;

namespace NCode.Identity.Secrets.AzureKeyVault.Tests;

public class SecretsLibraryRegistrationTests : BaseTests
{
    private const string VaultUri = "https://contoso.vault.azure.net";

    private static IConfiguration CreateConfiguration(
        params IEnumerable<(string Key, string? Value)> values
    ) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(x => KeyValuePair.Create(x.Key, x.Value)))
            .Build();

    private static ServiceCollection AddAzureKeyVaultRemote(
        IConfiguration configuration,
        IAzureKeyVaultClientFactory clientFactory,
        int times = 1
    )
    {
        var serviceCollection = new ServiceCollection();

        serviceCollection.AddSingleton(clientFactory);

        var builder = serviceCollection.AddSecretsLibrary();
        for (var i = 0; i < times; ++i)
        {
            builder.AddAzureKeyVaultRemoteKeyProvider(configuration);
        }

        return serviceCollection;
    }

    #region AddAzureKeyVaultRemoteKeyProvider Tests

    [Fact]
    public async Task AddAzureKeyVaultRemoteKeyProvider_RegistersProviderAndAlgorithmsWithoutCreatingClient()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = AddAzureKeyVaultRemote(
            CreateConfiguration(
                ("SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri", VaultUri)
            ),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var providers = provider.GetServices<IRemoteKeyProvider>().ToList();
        var sources = provider.GetServices<IRemoteKeyDescriptorSource>().ToList();
        var options = provider
            .GetRequiredService<IOptions<AzureKeyVaultRemoteKeyProviderOptions>>()
            .Value;

        Assert.Contains(providers, x => x.Name == RemoteKeyProviderNames.AzureKeyVault);
        Assert.Contains(providers, x => x is AzureKeyVaultRemoteKeyProvider);
        Assert.Contains(sources, x => x is AzureKeyVaultRemoteKeyDescriptors);
        Assert.Equal(VaultUri, options.VaultUri);
        Assert.True(options.HardwareProtected);
    }

    [Fact]
    public async Task AddAzureKeyVaultRemoteKeyProvider_ResolvesThroughTheCatalog()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = AddAzureKeyVaultRemote(
            CreateConfiguration(
                ("SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri", VaultUri)
            ),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var catalog = provider.GetRequiredService<IRemoteKeyProviderCatalog>();
        var descriptorCatalog = provider.GetRequiredService<IRemoteKeyDescriptorCatalog>();

        Assert.True(
            catalog.TryGetProvider(RemoteKeyProviderNames.AzureKeyVault, out var remoteProvider)
        );
        Assert.IsType<AzureKeyVaultRemoteKeyProvider>(remoteProvider);
        Assert.True(
            descriptorCatalog.TryGetAlgorithm(
                new RemoteKeyAlgorithmSelector
                {
                    Provider = RemoteKeyProviderNames.AzureKeyVault,
                    Algorithm = "RS256",
                    SecretType = SecretKeyTypes.Rsa,
                    KeySizeBits = 3072,
                },
                out var algorithm
            )
        );
        Assert.Equal("RSA", algorithm.KeySpec);
        var descriptor = Assert.Single(descriptorCatalog.Providers);
        Assert.True(descriptor.CreatesKeys);
    }

    [Fact]
    public void AddAzureKeyVaultRemoteKeyProvider_CalledTwice_AddsEachServiceOnce()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = AddAzureKeyVaultRemote(
            CreateConfiguration(
                ("SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri", VaultUri)
            ),
            clientFactory.Object,
            times: 2
        );

        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(IRemoteKeyProvider)
                && x.ImplementationType == typeof(AzureKeyVaultRemoteKeyProvider)
        );
        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(IRemoteKeyDescriptorSource)
                && x.ImplementationType == typeof(AzureKeyVaultRemoteKeyDescriptors)
        );
        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(IValidateOptions<AzureKeyVaultRemoteKeyProviderOptions>)
                && x.ImplementationType == typeof(AzureKeyVaultRemoteKeyProviderOptionsValidator)
        );
        Assert.Single(serviceCollection, x => x.ServiceType == typeof(IAzureKeyVaultClientFactory));
    }

    [Fact]
    public async Task AddAzureKeyVaultRemoteKeyProvider_NoVaultUri_DescribesAProviderThatCreatesNoKeys()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = AddAzureKeyVaultRemote(CreateConfiguration(), clientFactory.Object);

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<
            IOptions<AzureKeyVaultRemoteKeyProviderOptions>
        >();

        Assert.Null(options.Value.VaultUri);
        var descriptor = Assert.Single(
            provider.GetRequiredService<IRemoteKeyDescriptorCatalog>().Providers
        );
        Assert.False(descriptor.CreatesKeys);
    }

    [Fact]
    public async Task AddAzureKeyVaultRemoteKeyProvider_UnknownSetting_Throws()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = AddAzureKeyVaultRemote(
            CreateConfiguration(
                ("SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUrii", VaultUri)
            ),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<
            IOptions<AzureKeyVaultRemoteKeyProviderOptions>
        >();

        var exception = Assert.Throws<InvalidOperationException>(() => options.Value);
        Assert.Contains(
            AzureKeyVaultRemoteKeyProviderOptions.DefaultSectionName,
            exception.Message
        );
    }

    #endregion

    #region AddAzureKeyVaultRemoteKeyProviderIfConfigured Tests

    [Fact]
    public async Task AddAzureKeyVaultRemoteKeyProviderIfConfigured_SectionExists_RegistersProviderAndAlgorithms()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);

        serviceCollection
            .AddSecretsLibrary()
            .AddAzureKeyVaultRemoteKeyProviderIfConfigured(
                CreateConfiguration(
                    ("SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri", VaultUri)
                )
            );

        await using var provider = serviceCollection.BuildServiceProvider();
        var providers = provider.GetServices<IRemoteKeyProvider>().ToList();
        var sources = provider.GetServices<IRemoteKeyDescriptorSource>().ToList();

        Assert.Contains(providers, x => x is AzureKeyVaultRemoteKeyProvider);
        Assert.Contains(sources, x => x is AzureKeyVaultRemoteKeyDescriptors);
    }

    [Fact]
    public async Task AddAzureKeyVaultRemoteKeyProviderIfConfigured_NoSection_RegistersNeitherProviderNorAlgorithms()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);

        serviceCollection
            .AddSecretsLibrary()
            .AddAzureKeyVaultRemoteKeyProviderIfConfigured(CreateConfiguration());

        await using var provider = serviceCollection.BuildServiceProvider();

        Assert.DoesNotContain(
            provider.GetServices<IRemoteKeyProvider>(),
            x => x is AzureKeyVaultRemoteKeyProvider
        );
        Assert.DoesNotContain(
            provider.GetServices<IRemoteKeyDescriptorSource>(),
            x => x is AzureKeyVaultRemoteKeyDescriptors
        );
    }

    [Fact]
    public void AddAzureKeyVaultRemoteKeyProviderIfConfigured_NullBuilder_Throws()
    {
        IServiceBuilder<SecretsLibrary> builder = null!;

        Assert.Throws<ArgumentNullException>(() =>
            builder.AddAzureKeyVaultRemoteKeyProviderIfConfigured(CreateConfiguration())
        );
    }

    [Fact]
    public void AddAzureKeyVaultRemoteKeyProviderIfConfigured_NullConfiguration_Throws()
    {
        var builder = new ServiceCollection().AddSecretsLibrary();

        Assert.Throws<ArgumentNullException>(() =>
            builder.AddAzureKeyVaultRemoteKeyProviderIfConfigured(null!)
        );
    }

    #endregion
}
