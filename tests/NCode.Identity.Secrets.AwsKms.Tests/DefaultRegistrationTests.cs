// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NCode.Identity.Persistence.Stores;
using NCode.Identity.Secrets.AwsKms.Facades;
using NCode.Identity.Secrets.AwsKms.Options;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Identity.Secrets.Options;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.Options;
using NCode.Jose;
using NCode.Jose.Algorithms;
using NCode.Jose.JsonWebKeys;
using NCode.Secrets;
using NCode.Secrets.AwsKms;
using NCode.Secrets.AwsKms.Facades;
using NCode.Secrets.AwsKms.Options;
using Xunit;

namespace NCode.Identity.Secrets.AwsKms.Tests;

public class DefaultRegistrationTests : BaseTests
{
    private const string KeyArn =
        "arn:aws:kms:us-west-2:111122223333:key/1234abcd-12ab-34cd-56ef-1234567890ab";

    private static IConfiguration CreateConfiguration(
        params IEnumerable<(string Key, string? Value)> values
    ) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(x => KeyValuePair.Create(x.Key, x.Value)))
            .Build();

    private static ServiceCollection AddAwsKms(
        IConfiguration configuration,
        IAwsKmsKeyAccessClientFactory clientFactory
    )
    {
        var serviceCollection = new ServiceCollection();

        // A strict mock without setups fails the test when anything asks for a client, which is how the tests see
        // that registering and resolving the provider never creates one.
        serviceCollection.AddSingleton(clientFactory);

        serviceCollection
            .AddSecretsLibrary()
            .AddPersistenceLibrary()
            .AddAwsKmsKeyWrapper(configuration);

        return serviceCollection;
    }

    #region AddAwsKmsKeyWrapper Tests

    [Fact]
    public async Task AddAwsKmsKeyWrapper_RegistersProviderInCatalogWithoutCreatingClient()
    {
        var clientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        var serviceCollection = AddAwsKms(
            CreateConfiguration(("SecretProtection:RootKeyProviders:AwsKms:KeyArn", KeyArn)),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var rootKeyProviders = provider.GetServices<IKeyWrapper>().ToList();

        Assert.Contains(rootKeyProviders, x => x.Name == KeyWrapperNames.AwsKms);
        Assert.Contains(rootKeyProviders, x => x is AwsKmsKeyWrapper);
    }

    [Fact]
    public async Task AddAwsKmsKeyWrapper_OwnerRootKeyProviderIsAwsKms_BuildsWithValidateOnBuildAndResolvesWrappersAndOptions()
    {
        var clientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        var configuration = CreateConfiguration(
            ("SecretProtection:RootKeyProvider", KeyWrapperNames.AwsKms),
            ("SecretProtection:OwnerRootKeys:Providers:0", KeyWrapperNames.AwsKms),
            ("SecretProtection:RootKeyProviders:AwsKms:KeyArn", KeyArn)
        );
        var serviceCollection = AddAwsKms(configuration, clientFactory.Object);

        // The persistence library's services need a store factory, a JOSE serializer, a JSON Web Key projection catalog
        // and an algorithm provider to be constructed; this test never uses them.
        serviceCollection.AddSingleton(CreateStrictMock<IStoreManagerFactory>().Object);
        serviceCollection.AddSingleton(CreateStrictMock<IJoseSerializer>().Object);
        serviceCollection.AddSingleton(CreateStrictMock<IJsonWebKeyProjectionCatalog>().Object);
        serviceCollection.AddSingleton(CreateStrictMock<IAlgorithmCollectionProvider>().Object);
        serviceCollection
            .AddOptions<SecretProtectionOptions>()
            .Configure(options =>
                configuration.GetSection(SecretProtectionOptions.DefaultSectionName).Bind(options)
            );

        await using var provider = serviceCollection.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }
        );

        var wrappers = provider.GetRequiredService<IEnumerable<IKeyWrapper>>().ToList();
        var options = provider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value;

        Assert.Contains(wrappers, x => x is AwsKmsKeyWrapper);
        Assert.Equal(KeyWrapperNames.AwsKms, options.RootKeyProvider);
        Assert.Equal([KeyWrapperNames.AwsKms], options.OwnerRootKeys.Providers);
    }

    [Fact]
    public async Task AddAwsKmsKeyWrapper_UnknownSetting_Throws()
    {
        var clientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        var serviceCollection = AddAwsKms(
            CreateConfiguration(("SecretProtection:RootKeyProviders:AwsKms:KeyArnn", KeyArn)),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AwsKmsKeyWrapperOptions>>();

        var exception = Assert.Throws<InvalidOperationException>(() => options.Value);
        Assert.Contains(AwsKmsKeyWrapperOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public async Task AddAwsKmsKeyWrapper_KeyResidencyNamesRegions_ReplacesTheAllowedRegions()
    {
        var clientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        var serviceCollection = AddAwsKms(CreateConfiguration(), clientFactory.Object);
        serviceCollection.Configure<KeyResidencyOptions>(options =>
            options.CloudRegions = ["eu-west-1"]
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AwsKmsKeyWrapperOptions>>().Value;

        Assert.Equal(["eu-west-1"], options.AllowedRegions);
    }

    [Fact]
    public async Task AddAwsKmsKeyWrapper_KeyResidencyNamesRegions_ReplacesTheRemoteKeyProvidersAllowedRegions()
    {
        var clientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        var configuration = CreateConfiguration(
            ("SecretProtection:RemoteKeyProviders:AwsKms:Region", "eu-west-1"),
            ("SecretProtection:RemoteKeyProviders:AwsKms:TagPrefix", "ncode-identity")
        );
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);
        var secrets = serviceCollection.AddSecretsLibrary();
        secrets.AddAwsKmsRemoteKeyProvider(configuration);
        secrets.AddPersistenceLibrary().AddAwsKmsKeyWrapper(configuration);
        serviceCollection.Configure<KeyResidencyOptions>(options =>
            options.CloudRegions = ["eu-west-1"]
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AwsKmsRemoteKeyProviderOptions>>().Value;

        Assert.Equal(["eu-west-1"], options.AllowedRegions);
    }

    [Fact]
    public async Task AddAwsKmsKeyWrapper_RemoteKeyProviderRegionOutsideTheKeyResidency_FailsValidation()
    {
        var clientFactory = CreateStrictMock<IAwsKmsKeyAccessClientFactory>();
        var configuration = CreateConfiguration(
            ("SecretProtection:RemoteKeyProviders:AwsKms:Region", "us-west-2"),
            ("SecretProtection:RemoteKeyProviders:AwsKms:TagPrefix", "ncode-identity")
        );
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);
        var secrets = serviceCollection.AddSecretsLibrary();
        secrets.AddAwsKmsRemoteKeyProvider(configuration);
        secrets.AddPersistenceLibrary().AddAwsKmsKeyWrapper(configuration);
        serviceCollection.Configure<KeyResidencyOptions>(options =>
            options.CloudRegions = ["eu-west-1"]
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<AwsKmsRemoteKeyProviderOptions>>();

        var exception = Assert.Throws<OptionsValidationException>(() => options.Value);
        Assert.Contains("must be one of the allowed AWS regions: eu-west-1", exception.Message);
    }

    [Fact]
    public async Task AddAwsKmsKeyWrapper_RegistersTheAccessClientFactoryOverTheProvidersClientFactory()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection
            .AddSecretsLibrary()
            .AddPersistenceLibrary()
            .AddAwsKmsKeyWrapper(CreateConfiguration());

        await using var provider = serviceCollection.BuildServiceProvider();

        Assert.IsType<DefaultAwsKmsKeyAccessClientFactory>(
            provider.GetRequiredService<IAwsKmsKeyAccessClientFactory>()
        );
        Assert.IsType<DefaultAwsKmsClientFactory>(
            provider.GetRequiredService<IAwsKmsClientFactory>()
        );
    }

    #endregion
}
