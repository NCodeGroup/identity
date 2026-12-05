// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NCode.Identity.Registration;
using NCode.Identity.Secrets.AwsKms.Facades;
using NCode.Identity.Secrets.AwsKms.Options;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.RemoteKeys;
using Xunit;

namespace NCode.Identity.Secrets.AwsKms.Tests;

public class SecretsLibraryRegistrationTests : BaseTests
{
    private static IConfiguration CreateConfiguration(
        params IEnumerable<(string Key, string? Value)> values
    ) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(x => KeyValuePair.Create(x.Key, x.Value)))
            .Build();

    private static ServiceCollection AddAwsKmsRemote(
        IConfiguration configuration,
        IAwsKmsClientFactory clientFactory,
        int times = 1
    )
    {
        var serviceCollection = new ServiceCollection();

        serviceCollection.AddSingleton(clientFactory);

        var builder = serviceCollection.AddSecretsLibrary();
        for (var i = 0; i < times; ++i)
        {
            builder.AddAwsKmsRemoteKeyProvider(configuration);
        }

        return serviceCollection;
    }

    #region AddAwsKmsRemoteKeyProvider Tests

    [Fact]
    public async Task AddAwsKmsRemoteKeyProvider_RegistersProviderAndAlgorithmsWithoutCreatingClient()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = AddAwsKmsRemote(
            CreateConfiguration(("SecretProtection:RemoteKeyProviders:AwsKms:Region", "us-west-2")),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var providers = provider.GetServices<IRemoteKeyProvider>().ToList();
        var sources = provider.GetServices<IRemoteKeyDescriptorSource>().ToList();
        var options = provider.GetRequiredService<IOptions<AwsKmsRemoteKeyProviderOptions>>().Value;

        Assert.Contains(providers, x => x.Name == RemoteKeyProviderNames.AwsKms);
        Assert.Contains(providers, x => x is AwsKmsRemoteKeyProvider);
        Assert.Contains(sources, x => x is AwsKmsRemoteKeyDescriptors);
        Assert.Equal("us-west-2", options.Region);
        Assert.Equal(30, options.PendingWindowInDays);
    }

    [Fact]
    public async Task AddAwsKmsRemoteKeyProvider_ResolvesThroughTheCatalog()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = AddAwsKmsRemote(
            CreateConfiguration(("SecretProtection:RemoteKeyProviders:AwsKms:Region", "us-west-2")),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var catalog = provider.GetRequiredService<IRemoteKeyProviderCatalog>();
        var descriptorCatalog = provider.GetRequiredService<IRemoteKeyDescriptorCatalog>();

        Assert.True(catalog.TryGetProvider(RemoteKeyProviderNames.AwsKms, out var remoteProvider));
        Assert.IsType<AwsKmsRemoteKeyProvider>(remoteProvider);
        Assert.True(
            descriptorCatalog.TryGetAlgorithm(
                new RemoteKeyAlgorithmSelector
                {
                    Provider = RemoteKeyProviderNames.AwsKms,
                    Algorithm = "RS256",
                    SecretType = SecretKeyTypes.Rsa,
                    KeySizeBits = 3072,
                },
                out var algorithm
            )
        );
        Assert.Equal("RSA_3072", algorithm.KeySpec);
        var descriptor = Assert.Single(descriptorCatalog.Providers);
        Assert.True(descriptor.CreatesKeys);
    }

    [Fact]
    public void AddAwsKmsRemoteKeyProvider_CalledTwice_AddsEachServiceOnce()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = AddAwsKmsRemote(
            CreateConfiguration(("SecretProtection:RemoteKeyProviders:AwsKms:Region", "us-west-2")),
            clientFactory.Object,
            times: 2
        );

        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(IRemoteKeyProvider)
                && x.ImplementationType == typeof(AwsKmsRemoteKeyProvider)
        );
        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(IRemoteKeyDescriptorSource)
                && x.ImplementationType == typeof(AwsKmsRemoteKeyDescriptors)
        );
        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(IValidateOptions<AwsKmsRemoteKeyProviderOptions>)
                && x.ImplementationType == typeof(AwsKmsRemoteKeyProviderOptionsValidator)
        );
        Assert.Single(serviceCollection, x => x.ServiceType == typeof(IAwsKmsClientFactory));
    }

    [Fact]
    public async Task AddAwsKmsRemoteKeyProvider_NoRegion_DescribesAProviderThatCreatesNoKeys()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = AddAwsKmsRemote(CreateConfiguration(), clientFactory.Object);

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AwsKmsRemoteKeyProviderOptions>>();

        Assert.Null(options.Value.Region);
        var descriptor = Assert.Single(
            provider.GetRequiredService<IRemoteKeyDescriptorCatalog>().Providers
        );
        Assert.False(descriptor.CreatesKeys);
    }

    [Fact]
    public async Task AddAwsKmsRemoteKeyProvider_UnknownSetting_Throws()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = AddAwsKmsRemote(
            CreateConfiguration(
                ("SecretProtection:RemoteKeyProviders:AwsKms:Regionn", "us-west-2")
            ),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AwsKmsRemoteKeyProviderOptions>>();

        var exception = Assert.Throws<InvalidOperationException>(() => options.Value);
        Assert.Contains(AwsKmsRemoteKeyProviderOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public void AddAwsKmsRemoteKeyProvider_RegistersNoPostConfiguration()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = AddAwsKmsRemote(
            CreateConfiguration(("SecretProtection:RemoteKeyProviders:AwsKms:Region", "us-west-2")),
            clientFactory.Object
        );

        Assert.DoesNotContain(
            serviceCollection,
            d => d.ServiceType == typeof(IPostConfigureOptions<AwsKmsRemoteKeyProviderOptions>)
        );
    }

    #endregion

    #region AddAwsKmsRemoteKeyProviderIfConfigured Tests

    [Fact]
    public async Task AddAwsKmsRemoteKeyProviderIfConfigured_SectionExists_RegistersProviderAndAlgorithms()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);

        serviceCollection
            .AddSecretsLibrary()
            .AddAwsKmsRemoteKeyProviderIfConfigured(
                CreateConfiguration(
                    ("SecretProtection:RemoteKeyProviders:AwsKms:Region", "us-west-2")
                )
            );

        await using var provider = serviceCollection.BuildServiceProvider();
        var providers = provider.GetServices<IRemoteKeyProvider>().ToList();
        var sources = provider.GetServices<IRemoteKeyDescriptorSource>().ToList();

        Assert.Contains(providers, x => x is AwsKmsRemoteKeyProvider);
        Assert.Contains(sources, x => x is AwsKmsRemoteKeyDescriptors);
    }

    [Fact]
    public async Task AddAwsKmsRemoteKeyProviderIfConfigured_NoSection_RegistersNeitherProviderNorAlgorithms()
    {
        var clientFactory = CreateStrictMock<IAwsKmsClientFactory>();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);

        serviceCollection
            .AddSecretsLibrary()
            .AddAwsKmsRemoteKeyProviderIfConfigured(CreateConfiguration());

        await using var provider = serviceCollection.BuildServiceProvider();

        Assert.DoesNotContain(
            provider.GetServices<IRemoteKeyProvider>(),
            x => x is AwsKmsRemoteKeyProvider
        );
        Assert.DoesNotContain(
            provider.GetServices<IRemoteKeyDescriptorSource>(),
            x => x is AwsKmsRemoteKeyDescriptors
        );
    }

    [Fact]
    public void AddAwsKmsRemoteKeyProviderIfConfigured_NullBuilder_Throws()
    {
        IServiceBuilder<SecretsLibrary> builder = null!;

        Assert.Throws<ArgumentNullException>(() =>
            builder.AddAwsKmsRemoteKeyProviderIfConfigured(CreateConfiguration())
        );
    }

    [Fact]
    public void AddAwsKmsRemoteKeyProviderIfConfigured_NullConfiguration_Throws()
    {
        var builder = new ServiceCollection().AddSecretsLibrary();

        Assert.Throws<ArgumentNullException>(() =>
            builder.AddAwsKmsRemoteKeyProviderIfConfigured(null!)
        );
    }

    #endregion
}
