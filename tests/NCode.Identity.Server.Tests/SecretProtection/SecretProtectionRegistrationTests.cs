// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NCode.Identity.AspNetCore;
using NCode.Identity.Secrets.Persistence.Options;
using NCode.Identity.Server.SecretProtection;
using Xunit;

namespace NCode.Identity.Server.Tests;

public class SecretProtectionRegistrationTests : BaseTests
{
    private sealed class StubHostedService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static IConfiguration CreateConfiguration(
        Dictionary<string, string?> configurationData
    ) => new ConfigurationBuilder().AddInMemoryCollection(configurationData).Build();

    private ServiceCollection AddSecretProtection(
        Dictionary<string, string?> configurationData,
        ServiceCollection? serviceCollection = null
    )
    {
        serviceCollection ??= [];

        var builder = CreateStrictMock<IIdentityServerBuilder>();
        builder.Setup(x => x.ServiceCollection).Returns(serviceCollection).Verifiable();

        SecretProtectionRegistration.AddSecretProtection(
            builder.Object,
            CreateConfiguration(configurationData)
        );

        return serviceCollection;
    }

    private static bool IsWarmup(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType == typeof(PlatformSecretProtectorWarmup);

    private static bool IsKeyRingGate(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType == typeof(DataProtectionKeyRingGate);

    private static bool IsRefreshService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType == typeof(PlatformSecretProtectorRefreshService);

    #region AddSecretProtection Tests

    [Fact]
    public void AddSecretProtection_UnknownChild_Throws()
    {
        // The builder is never touched: the strict mock rejects any access, so the check runs before anything is registered.
        var builder = CreateStrictMock<IIdentityServerBuilder>();
        var configuration = CreateConfiguration(
            new Dictionary<string, string?> { ["SecretProtection:Provider"] = "local" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            SecretProtectionRegistration.AddSecretProtection(builder.Object, configuration)
        );

        Assert.Contains("'SecretProtection:Provider'", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SecretProtection:RootKeyProvider")]
    [InlineData("secretprotection:ROOTKEYPROVIDER")]
    [InlineData("SecretProtection:recovery:Disabled")]
    [InlineData("SecretProtection:MASTERKEYS:DestroyRetired")]
    [InlineData("SecretProtection:OWNERROOTKEYS:RetryInterval")]
    [InlineData("SecretProtection:ROOTKEYPROVIDERS:Local:KeyPath")]
    public void AddSecretProtection_KnownChildInAnyCase_DoesNotThrow(string key)
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?> { [key] = "true" }
        );

        Assert.Single(serviceCollection, IsWarmup);
    }

    [Theory]
    [InlineData(
        "SecretProtection:RemoteKeyProviders:AwsKms:Region",
        "us-west-2",
        "SecretProtection:RemoteKeyProviders:AwsKms:TagPrefix"
    )]
    [InlineData(
        "SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri",
        "https://contoso.vault.azure.net",
        "SecretProtection:RemoteKeyProviders:AzureKeyVault:TagPrefix"
    )]
    [InlineData(
        "SecretProtection:RemoteKeyProviders:GoogleCloudKms:KeyRing",
        "projects/p/locations/l/keyRings/r",
        "SecretProtection:RemoteKeyProviders:GoogleCloudKms:LabelPrefix"
    )]
    [InlineData(
        "secretprotection:REMOTEKEYPROVIDERS:Contoso:Endpoint",
        "https://kms.contoso.example",
        null
    )]
    public void AddSecretProtection_RemoteKeyProviderSection_DoesNotThrow(
        string key,
        string value,
        string? prefixKey
    )
    {
        var settings = new Dictionary<string, string?> { [key] = value };
        if (prefixKey is not null)
        {
            settings[prefixKey] = "ncode-identity";
        }

        var serviceCollection = AddSecretProtection(settings);

        Assert.Single(serviceCollection, IsWarmup);
    }

    [Fact]
    public void AddSecretProtection_UnknownChildBesideRemoteKeyProviders_ThrowsNamingOnlyTheUnknownChild()
    {
        // The builder is never touched: the strict mock rejects any access, so the check runs before anything is registered.
        var builder = CreateStrictMock<IIdentityServerBuilder>();
        var configuration = CreateConfiguration(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RemoteKeyProviders:AwsKms:Region"] = "us-west-2",
                ["SecretProtection:RemoteKeyProviders:AwsKms:TagPrefix"] = "ncode-identity",
                ["SecretProtection:RemoteKeyProvider:AwsKms:Region"] = "us-west-2",
            }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            SecretProtectionRegistration.AddSecretProtection(builder.Object, configuration)
        );

        Assert.Contains(
            "'SecretProtection:RemoteKeyProvider'",
            exception.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "'SecretProtection:RemoteKeyProviders'",
            exception.Message,
            StringComparison.Ordinal
        );
        Assert.EndsWith(
            "Its recognized keys are MasterKeys, OwnerRootKeys, Recovery, RemoteKeyProviders, RemoteKeys, RootKeyProvider, RootKeyProviders.",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void AddSecretProtection_BindsRootKeyProviderAndRecovery()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "aws-kms",
                ["SecretProtection:Recovery:PublicKeyPath"] = "/recovery/recovery-public.pem",
                ["SecretProtection:Recovery:Disabled"] = "false",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var options = serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value;

        Assert.Equal("aws-kms", options.RootKeyProvider);
        Assert.Equal("/recovery/recovery-public.pem", options.Recovery.PublicKeyPath);
        Assert.False(options.Recovery.Disabled);
    }

    [Fact]
    public void AddSecretProtection_BindsMasterKeys()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["SecretProtection:MasterKeys:RotationPeriod"] = "180.00:00:00",
                ["SecretProtection:MasterKeys:RefreshInterval"] = "00:10:00",
                ["SecretProtection:MasterKeys:RetirementGrace"] = "7.00:00:00",
                ["SecretProtection:MasterKeys:MaintenanceInterval"] = "12:00:00",
                ["SecretProtection:MasterKeys:DestroyRetired"] = "false",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var keys = serviceProvider
            .GetRequiredService<IOptions<SecretProtectionOptions>>()
            .Value.MasterKeys;

        Assert.Equal(TimeSpan.FromDays(180), keys.RotationPeriod);
        Assert.Equal(TimeSpan.FromMinutes(10), keys.RefreshInterval);
        Assert.Equal(TimeSpan.FromDays(7), keys.RetirementGrace);
        Assert.Equal(TimeSpan.FromHours(12), keys.MaintenanceInterval);
        Assert.False(keys.DestroyRetired);
    }

    [Fact]
    public void AddSecretProtection_BindsOwnerRootKeys()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["SecretProtection:OwnerRootKeys:Providers:0"] = "aws-kms",
                ["SecretProtection:OwnerRootKeys:Providers:1"] = "azure-key-vault",
                ["SecretProtection:OwnerRootKeys:ValidationInterval"] = "02:00:00",
                ["SecretProtection:OwnerRootKeys:RetryInterval"] = "00:00:30",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var rootKeys = serviceProvider
            .GetRequiredService<IOptions<SecretProtectionOptions>>()
            .Value.OwnerRootKeys;

        Assert.Equal(["aws-kms", "azure-key-vault"], rootKeys.Providers);
        Assert.Equal(TimeSpan.FromHours(2), rootKeys.ValidationInterval);
        Assert.Equal(TimeSpan.FromSeconds(30), rootKeys.RetryInterval);
    }

    [Fact]
    public void AddSecretProtection_NoOwnerRootKeys_AllowsNoProviderAndDefaultsTheIntervals()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?> { ["SecretProtection:RootKeyProvider"] = "ephemeral" }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var rootKeys = serviceProvider
            .GetRequiredService<IOptions<SecretProtectionOptions>>()
            .Value.OwnerRootKeys;

        Assert.Empty(rootKeys.Providers);
        Assert.Equal(TimeSpan.FromHours(1), rootKeys.ValidationInterval);
        Assert.Equal(TimeSpan.FromMinutes(1), rootKeys.RetryInterval);
    }

    [Fact]
    public void AddSecretProtection_UnknownOwnerRootKeysChild_FailsStrictBinding()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["SecretProtection:OwnerRootKeys:Provider"] = "aws-kms",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        Assert.ThrowsAny<Exception>(() =>
            serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value
        );
    }

    [Fact]
    public void AddSecretProtection_UnknownMasterKeysChild_FailsStrictBinding()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["SecretProtection:MasterKeys:Rotation"] = "1.00:00:00",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        Assert.ThrowsAny<Exception>(() =>
            serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value
        );
    }

    [Fact]
    public void AddSecretProtection_RemoteKeysSection_BindsIt()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["SecretProtection:RemoteKeys:Deployment"] = "prod-eu",
                ["SecretProtection:RemoteKeys:SweepInterval"] = "12:00:00",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var keys = serviceProvider
            .GetRequiredService<IOptions<SecretProtectionOptions>>()
            .Value.RemoteKeys;

        Assert.Equal("prod-eu", keys.Deployment);
        Assert.Equal(TimeSpan.FromHours(12), keys.SweepInterval);
    }

    [Fact]
    public void AddSecretProtection_UnknownRemoteKeysMember_Throws()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["SecretProtection:RemoteKeys:Deploy"] = "prod-eu",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        Assert.ThrowsAny<Exception>(() =>
            serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddSecretProtection_WhenRootKeyProviderIsBlank_FailsValidation(
        string? rootKeyProvider
    )
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProvider"] = rootKeyProvider,
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value
        );

        Assert.Contains(
            $"{SecretProtectionOptionsValidator.RootKeyProviderKey} is required",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void AddSecretProtection_WhenRootKeyProviderIsEphemeral_BindsIt()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?> { ["SecretProtection:RootKeyProvider"] = "ephemeral" }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var options = serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value;

        Assert.Equal("ephemeral", options.RootKeyProvider);
    }

    [Fact]
    public void AddSecretProtection_WhenRecoveryHasUnknownKey_Throws()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?> { ["SecretProtection:Recovery:Path"] = "/recovery" }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<SecretProtectionOptions>>().Value
        );

        Assert.Contains("'Path'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddSecretProtection_BindsLocalOptions()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProviders:Local:KeyPath"] = "/root-key/key",
                ["SecretProtection:RootKeyProviders:Local:Key"] = "inline-key",
                ["SecretProtection:RootKeyProviders:Local:PreviousKeyPaths:0"] = "/root-key/old-1",
                ["SecretProtection:RootKeyProviders:Local:PreviousKeyPaths:1"] = "/root-key/old-2",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var options = serviceProvider.GetRequiredService<IOptions<LocalKeyWrapperOptions>>().Value;

        Assert.Equal("/root-key/key", options.KeyPath);
        Assert.Equal("inline-key", options.Key);
        Assert.Equal(["/root-key/old-1", "/root-key/old-2"], options.PreviousKeyPaths);
    }

    [Fact]
    public void AddSecretProtection_WhenLocalHasUnknownKey_Throws()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["SecretProtection:RootKeyProviders:Local:Path"] = "/root-key/key",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<LocalKeyWrapperOptions>>().Value
        );

        Assert.Contains("'Path'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddSecretProtection_BindsTheRevokedKeyRingKeyIds()
    {
        var firstKeyId = Guid.Parse("6d1f7c0e-0c62-4d6e-9a71-1d6a2f3d9b11");
        var secondKeyId = Guid.Parse("0b9c2b5e-3f4d-4f6a-8c7e-5a1d2e3f4a5b");
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["DataProtectionKeyRing:RevokedKeyIds:0"] = firstKeyId.ToString(),
                ["DataProtectionKeyRing:RevokedKeyIds:1"] = secondKeyId.ToString(),
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var options = serviceProvider
            .GetRequiredService<IOptions<DataProtectionKeyRingOptions>>()
            .Value;

        Assert.Equal([firstKeyId, secondKeyId], options.RevokedKeyIds);
    }

    [Fact]
    public void AddSecretProtection_WhenTheKeyRingSectionHasAnUnknownKey_Throws()
    {
        var serviceCollection = AddSecretProtection(
            new Dictionary<string, string?>
            {
                ["DataProtectionKeyRing:RevokedKeys:0"] = "6d1f7c0e-0c62-4d6e-9a71-1d6a2f3d9b11",
            }
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<DataProtectionKeyRingOptions>>().Value
        );

        Assert.Contains("'RevokedKeys'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddSecretProtection_InsertsTheWarmupThenTheKeyRingGateFirst()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton<IHostedService, StubHostedService>();

        AddSecretProtection([], serviceCollection);

        Assert.True(IsWarmup(serviceCollection[0]));
        Assert.True(IsKeyRingGate(serviceCollection[1]));
        Assert.Equal(typeof(StubHostedService), serviceCollection[2].ImplementationType);
    }

    [Fact]
    public void AddSecretProtection_RegistersTheRefreshServiceAfterTheKeyRingGate()
    {
        var serviceCollection = AddSecretProtection([]);

        var gate = serviceCollection.ToList().FindIndex(d => IsKeyRingGate(d));
        var refresh = serviceCollection.ToList().FindIndex(d => IsRefreshService(d));

        Assert.True(gate >= 0);
        Assert.True(refresh > gate);
    }

    [Fact]
    public void AddSecretProtection_CalledTwice_RegistersTheRefreshServiceOnce()
    {
        var serviceCollection = AddSecretProtection([]);
        AddSecretProtection([], serviceCollection);

        Assert.Single(serviceCollection, IsRefreshService);
    }

    [Fact]
    public void AddSecretProtection_CalledTwice_RegistersWarmupOnce()
    {
        var serviceCollection = AddSecretProtection([]);
        AddSecretProtection([], serviceCollection);

        Assert.Single(serviceCollection, IsWarmup);
        Assert.Single(serviceCollection, IsKeyRingGate);
        Assert.Single(
            serviceCollection,
            descriptor => descriptor.ServiceType == typeof(PlatformSecretProtectorHolder)
        );
    }

    [Fact]
    public void AddSecretProtection_SetsXmlEncryptor()
    {
        var serviceCollection = AddSecretProtection([]);
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var options = serviceProvider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;

        Assert.IsType<MasterKeyXmlEncryptor>(options.XmlEncryptor);
    }

    [Fact]
    public void AddSecretProtection_WithNoLocalDevelopmentMode_RegistersOneThatIsOff()
    {
        var serviceCollection = AddSecretProtection([]);
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        var mode = serviceProvider.GetRequiredService<LocalDevelopmentMode>();

        Assert.False(mode.Enabled);
    }

    [Fact]
    public void AddSecretProtection_WithALocalDevelopmentMode_KeepsIt()
    {
        var mode = new LocalDevelopmentMode(true);
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(mode);

        AddSecretProtection([], serviceCollection);

        var descriptor = Assert.Single(
            serviceCollection,
            descriptor => descriptor.ServiceType == typeof(LocalDevelopmentMode)
        );
        Assert.Same(mode, descriptor.ImplementationInstance);
    }

    #endregion
}
