// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NCode.Identity.Secrets.GoogleCloudKms.Facades;
using NCode.Identity.Secrets.GoogleCloudKms.Options;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Identity.Secrets.Options;
using NCode.Identity.Secrets.Persistence;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.GoogleCloudKms;
using NCode.Jose.Secrets.GoogleCloudKms.Facades;
using NCode.Jose.Secrets.GoogleCloudKms.Options;
using Xunit;

namespace NCode.Identity.Secrets.GoogleCloudKms.Tests;

public class DefaultRegistrationTests : BaseTests
{
    private const string KeyName =
        "projects/my-project/locations/us-central1/keyRings/ncode-identity/cryptoKeys/root";

    private const string KeyRing =
        "projects/my-project/locations/us-central1/keyRings/ncode-identity";

    private static IConfiguration CreateConfiguration(
        params IEnumerable<(string Key, string? Value)> values
    ) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(x => KeyValuePair.Create(x.Key, x.Value)))
            .Build();

    private static ServiceCollection AddGoogleCloudKms(
        IConfiguration configuration,
        IGoogleCloudKmsKeyAccessClientFactory clientFactory
    )
    {
        var serviceCollection = new ServiceCollection();

        // A strict mock without setups fails the test when anything asks for a client, which is how the tests see
        // that registering and resolving the provider never creates one.
        serviceCollection.AddSingleton(clientFactory);

        serviceCollection
            .AddSecretsLibrary()
            .AddPersistenceLibrary()
            .AddGoogleCloudKmsKeyWrapper(configuration);

        return serviceCollection;
    }

    #region AddGoogleCloudKmsKeyWrapper Tests

    [Fact]
    public async Task AddGoogleCloudKmsKeyWrapper_RegistersProviderInCatalogWithoutCreatingClient()
    {
        var clientFactory = CreateStrictMock<IGoogleCloudKmsKeyAccessClientFactory>();
        var serviceCollection = AddGoogleCloudKms(
            CreateConfiguration(
                ("SecretProtection:RootKeyProviders:GoogleCloudKms:KeyName", KeyName)
            ),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var rootKeyProviders = provider.GetServices<IKeyWrapper>().ToList();

        Assert.Contains(rootKeyProviders, x => x.Name == KeyWrapperNames.GoogleCloudKms);
        Assert.Contains(rootKeyProviders, x => x is GoogleCloudKmsKeyWrapper);
    }

    [Fact]
    public async Task AddGoogleCloudKmsKeyWrapper_UnknownSetting_Throws()
    {
        var clientFactory = CreateStrictMock<IGoogleCloudKmsKeyAccessClientFactory>();
        var serviceCollection = AddGoogleCloudKms(
            CreateConfiguration(
                ("SecretProtection:RootKeyProviders:GoogleCloudKms:KeyNamee", KeyName)
            ),
            clientFactory.Object
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<GoogleCloudKmsKeyWrapperOptions>>();

        var exception = Assert.Throws<InvalidOperationException>(() => options.Value);
        Assert.Contains(GoogleCloudKmsKeyWrapperOptions.DefaultSectionName, exception.Message);
    }

    [Fact]
    public async Task AddGoogleCloudKmsKeyWrapper_KeyResidencyNamesLocations_ReplacesTheAllowedLocations()
    {
        var clientFactory = CreateStrictMock<IGoogleCloudKmsKeyAccessClientFactory>();
        var serviceCollection = AddGoogleCloudKms(CreateConfiguration(), clientFactory.Object);
        serviceCollection.Configure<KeyResidencyOptions>(options =>
            options.CloudRegions = ["europe-west1"]
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider
            .GetRequiredService<IOptions<GoogleCloudKmsKeyWrapperOptions>>()
            .Value;

        Assert.Equal(["europe-west1"], options.AllowedLocations);
    }

    [Fact]
    public async Task AddGoogleCloudKmsKeyWrapper_KeyResidencyNamesLocations_ReplacesTheRemoteKeyProvidersAllowedLocations()
    {
        var clientFactory = CreateStrictMock<IGoogleCloudKmsKeyAccessClientFactory>();
        var configuration = CreateConfiguration(
            ("SecretProtection:RemoteKeyProviders:GoogleCloudKms:KeyRing", KeyRing),
            ("SecretProtection:RemoteKeyProviders:GoogleCloudKms:LabelPrefix", "ncode-identity")
        );
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);
        var secrets = serviceCollection.AddSecretsLibrary();
        secrets.AddGoogleCloudKmsRemoteKeyProvider(configuration);
        secrets.AddPersistenceLibrary().AddGoogleCloudKmsKeyWrapper(configuration);
        serviceCollection.Configure<KeyResidencyOptions>(options =>
            options.CloudRegions = ["us-central1"]
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider
            .GetRequiredService<IOptions<GoogleCloudKmsRemoteKeyProviderOptions>>()
            .Value;

        Assert.Equal(["us-central1"], options.AllowedLocations);
    }

    [Fact]
    public async Task AddGoogleCloudKmsKeyWrapper_RemoteKeyProviderKeyRingOutsideTheKeyResidency_FailsValidation()
    {
        var clientFactory = CreateStrictMock<IGoogleCloudKmsKeyAccessClientFactory>();
        var configuration = CreateConfiguration(
            ("SecretProtection:RemoteKeyProviders:GoogleCloudKms:KeyRing", KeyRing),
            ("SecretProtection:RemoteKeyProviders:GoogleCloudKms:LabelPrefix", "ncode-identity")
        );
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(clientFactory.Object);
        var secrets = serviceCollection.AddSecretsLibrary();
        secrets.AddGoogleCloudKmsRemoteKeyProvider(configuration);
        secrets.AddPersistenceLibrary().AddGoogleCloudKmsKeyWrapper(configuration);
        serviceCollection.Configure<KeyResidencyOptions>(options =>
            options.CloudRegions = ["europe-west1"]
        );

        await using var provider = serviceCollection.BuildServiceProvider();
        var options = provider.GetRequiredService<
            IOptions<GoogleCloudKmsRemoteKeyProviderOptions>
        >();

        var exception = Assert.Throws<OptionsValidationException>(() => options.Value);
        Assert.Contains(
            "must be in one of the allowed Cloud KMS locations: europe-west1",
            exception.Message
        );
    }

    [Fact]
    public async Task AddGoogleCloudKmsKeyWrapper_RegistersTheAccessClientFactoryOverTheProvidersClientFactory()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection
            .AddSecretsLibrary()
            .AddPersistenceLibrary()
            .AddGoogleCloudKmsKeyWrapper(CreateConfiguration());

        await using var provider = serviceCollection.BuildServiceProvider();

        Assert.IsType<DefaultGoogleCloudKmsKeyAccessClientFactory>(
            provider.GetRequiredService<IGoogleCloudKmsKeyAccessClientFactory>()
        );
        Assert.IsType<DefaultGoogleCloudKmsClientFactory>(
            provider.GetRequiredService<IGoogleCloudKmsClientFactory>()
        );
    }

    #endregion
}
