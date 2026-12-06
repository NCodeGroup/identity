// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Threading.Channels;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using NCode.Identity.Dispatch.Options;
using NCode.Identity.OpenId;
using NCode.Identity.OpenId.Authentication.Admission;
using NCode.Identity.OpenId.Authentication.ClientCertificates;
using NCode.Identity.OpenId.Authentication.OutboundHttp;
using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Authentication.Sessions;
using NCode.Identity.OpenId.Authentication.Usage;
using NCode.Identity.OpenId.Client;
using NCode.Identity.OpenId.GlobalDirectory;
using NCode.Identity.OpenId.Setup;
using NCode.Identity.OpenId.Tenants;
using NCode.Identity.Secrets.AwsKms.Options;
using NCode.Identity.Secrets.AzureKeyVault.Options;
using NCode.Identity.Secrets.GoogleCloudKms.Options;
using NCode.Identity.Secrets.Options;
using NCode.Identity.Secrets.Persistence;
using NCode.Identity.Secrets.Persistence.Protection;
using NCode.Identity.Server.DevelopmentEnvironment;
using NCode.Identity.Server.Frontend;
using NCode.Identity.SharedState.Options;
using NCode.Jose;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.AwsKms.Options;
using NCode.Jose.Secrets.AzureKeyVault.Options;
using NCode.Jose.Secrets.Collections;
using NCode.Jose.Secrets.GoogleCloudKms.Options;
using NCode.Jose.Secrets.RemoteKeys;
using NCode.Jwt;
using NCode.Registration;
using Xunit;

namespace NCode.Identity.Server.Tests;

public sealed class IdentityServerBuilderExtensionsTests : BaseTests
{
    #region AddConfiguration Tests

    [Fact]
    public void AddConfiguration_WhenTenantResolutionConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantResolution:StrategyCode"] = "DynamicByPath",
                ["OpenId:TenantResolution:Root:TenantId"] = "control",
                ["OpenId:TenantResolution:Root:DisplayName"] = "Control Plane",
                ["OpenId:TenantResolution:Root:TeamId"] = "operators",
                ["OpenId:TenantResolution:Root:TeamDisplayName"] = "Operators",
                ["OpenId:TenantResolution:StaticSingle:TenantId"] = "acme",
                ["OpenId:TenantResolution:StaticSingle:TenantPath"] = "/identity",
                ["OpenId:TenantResolution:StaticSingle:Issuer"] = "https://op.example/identity",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<TenantResolutionOptions>>().Value;

        Assert.Equal("DynamicByPath", options.StrategyCode);
        Assert.Equal("control", options.Root.TenantId);
        Assert.Equal("Control Plane", options.Root.DisplayName);
        Assert.Equal("operators", options.Root.TeamId);
        Assert.Equal("Operators", options.Root.TeamDisplayName);
        Assert.NotNull(options.StaticSingle);
        Assert.Equal("acme", options.StaticSingle.TenantId);
        Assert.Equal("/identity", options.StaticSingle.TenantPath);
        Assert.Equal("https://op.example/identity", options.StaticSingle.Issuer);
    }

    [Fact]
    public void AddConfiguration_WhenTenantResolutionIsPlacedUnderTenant_Throws()
    {
        // The shape the reference host once shipped: tenant selection written into the materialization section, where
        // it bound to nothing and was silently ignored.
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:Tenant:Mode"] = "StaticSingle",
                ["OpenId:Tenant:StaticSingle:TenantPath"] = "/",
            }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<OpenIdOptions>>().Value
        );

        Assert.Contains("'OpenId:Tenant'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Mode'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'StaticSingle'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenTenantResolutionHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["OpenId:TenantResolution:Mode"] = "StaticSingle" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<TenantResolutionOptions>>().Value
        );

        Assert.Contains("'OpenId:TenantResolution'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Mode'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenApiReferenceConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["ApiReference:DocumentEnabled"] = "true",
                ["ApiReference:PageEnabled"] = "true",
            }
        );

        var options = serviceProvider
            .GetRequiredService<IOptions<IdentityServerApiReferenceOptions>>()
            .Value;

        Assert.True(options.DocumentEnabled);
        Assert.True(options.PageEnabled);
    }

    [Fact]
    public void AddConfiguration_WhenApiReferenceNotConfigured_LeavesItOff()
    {
        using var serviceProvider = BuildConfiguredServiceProvider([]);

        var options = serviceProvider
            .GetRequiredService<IOptions<IdentityServerApiReferenceOptions>>()
            .Value;

        Assert.False(options.DocumentEnabled);
        Assert.False(options.PageEnabled);
    }

    [Fact]
    public void AddConfiguration_WhenTheApiReferencePageIsEnabled_GivesSetupItsPath()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["ApiReference:DocumentEnabled"] = "true",
                ["ApiReference:PageEnabled"] = "true",
            }
        );

        var options = serviceProvider
            .GetRequiredService<IOptions<SetupInstanceLinksOptions>>()
            .Value;

        Assert.Equal(IdentityServerApiReferenceOptions.PagePath, options.ApiReferencePath);
    }

    [Fact]
    public void AddConfiguration_WhenTheApiReferencePageIsDisabled_GivesSetupNoPath()
    {
        using var serviceProvider = BuildConfiguredServiceProvider([]);

        var options = serviceProvider
            .GetRequiredService<IOptions<SetupInstanceLinksOptions>>()
            .Value;

        Assert.Null(options.ApiReferencePath);
    }

    [Fact]
    public void AddConfiguration_WhenApiReferenceHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["ApiReference:Enabled"] = "true" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<IdentityServerApiReferenceOptions>>().Value
        );

        Assert.Contains("'Enabled'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenStrategyOptionsHaveUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantResolution:StaticSingle:Path"] = "/identity",
            }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<TenantResolutionOptions>>().Value
        );

        Assert.Contains("'Path'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenOpenIdSectionHasUnknownSubsection_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantResolutions:StrategyCode"] = "DynamicByHost",
            }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<OpenIdOptions>>().Value
        );

        Assert.Contains("'OpenId:TenantResolutions'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenPlatformAndTenantConfigured_BindsThem()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:Platform:Settings:grant_types_supported:0"] = "authorization_code",
                ["OpenId:Tenant:TenantCacheLifetime"] = "00:30:00",
                ["OpenId:Team:SettingsPeriodicRefreshInterval"] = "00:07:00",
                ["OpenId:Team:TeamCacheLifetime"] = "00:40:00",
                ["OpenId:Team:ReconciliationLeaseDuration"] = "00:20:00",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<OpenIdOptions>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(30), options.Tenant.TenantCacheLifetime);
        Assert.Equal(TimeSpan.FromMinutes(7), options.Team.SettingsPeriodicRefreshInterval);
        Assert.Equal(TimeSpan.FromMinutes(40), options.Team.TeamCacheLifetime);
        Assert.Equal(TimeSpan.FromMinutes(20), options.Team.ReconciliationLeaseDuration);
        Assert.NotNull(options.Platform.Settings);
        Assert.Equal("OpenId:Platform:Settings", options.Platform.Settings.Path);
        Assert.Equal("authorization_code", options.Platform.Settings["grant_types_supported:0"]);
    }

    [Fact]
    public void AddConfiguration_WhenTeamHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["OpenId:Team:CacheLifetime"] = "00:30:00" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<OpenIdOptions>>().Value
        );

        Assert.Contains("'OpenId:Team'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'CacheLifetime'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenPlatformSectionAbsent_StillAssignsTheSettingsSection()
    {
        using var serviceProvider = BuildConfiguredServiceProvider([]);

        var options = serviceProvider.GetRequiredService<IOptions<OpenIdOptions>>().Value;

        Assert.NotNull(options.Platform.Settings);
        Assert.Equal("OpenId:Platform:Settings", options.Platform.Settings.Path);
    }

    [Fact]
    public void AddConfiguration_WhenMutualTlsConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:MutualTls:CertificateHeaderName"] = "X-Client-Cert",
            }
        );

        var options = serviceProvider
            .GetRequiredService<IOptions<MutualTlsForwardingOptions>>()
            .Value;

        Assert.Equal("X-Client-Cert", options.CertificateHeaderName);
    }

    [Fact]
    public void AddConfiguration_WhenAdmissionConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:Admission:ConcurrencyLimit"] = "64",
                ["OpenId:Admission:RetryAfter"] = "00:00:02",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<AdmissionOptions>>().Value;

        Assert.Equal(64, options.ConcurrencyLimit);
        Assert.Equal(TimeSpan.FromSeconds(2), options.RetryAfter);
    }

    [Fact]
    public void AddConfiguration_WhenAdmissionHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["OpenId:Admission:Limit"] = "64" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<AdmissionOptions>>().Value
        );

        Assert.Contains("'OpenId:Admission'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Limit'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenGrantRetentionConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:GrantRetention:Retention"] = "7.00:00:00",
                ["OpenId:GrantRetention:PruneInterval"] = "00:30:00",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<GrantRetentionOptions>>().Value;

        Assert.Equal(TimeSpan.FromDays(7), options.Retention);
        Assert.Equal(TimeSpan.FromMinutes(30), options.PruneInterval);
    }

    [Fact]
    public void AddConfiguration_WhenGrantRetentionHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["OpenId:GrantRetention:Interval"] = "00:30:00" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<GrantRetentionOptions>>().Value
        );

        Assert.Contains("'OpenId:GrantRetention'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Interval'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenClientCertificateRevocationConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:ClientCertificateRevocation:FetchTimeout"] = "00:00:10",
                ["OpenId:ClientCertificateRevocation:FailureCacheDuration"] = "00:05:00",
            }
        );

        var options = serviceProvider
            .GetRequiredService<IOptions<ClientCertificateRevocationOptions>>()
            .Value;

        Assert.Equal(TimeSpan.FromSeconds(10), options.FetchTimeout);
        Assert.Equal(TimeSpan.FromMinutes(5), options.FailureCacheDuration);
    }

    [Fact]
    public void AddConfiguration_WhenClientCertificateRevocationHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:ClientCertificateRevocation:Timeout"] = "00:00:10",
            }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<ClientCertificateRevocationOptions>>().Value
        );

        Assert.Contains(
            "'OpenId:ClientCertificateRevocation'",
            exception.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("'Timeout'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenOutboundHttpConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:OutboundHttp:AttemptTimeout"] = "00:00:05",
                ["OpenId:OutboundHttp:MaxRetryAttempts"] = "1",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<OutboundHttpOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(5), options.AttemptTimeout);
        Assert.Equal(1, options.MaxRetryAttempts);
    }

    [Fact]
    public void AddConfiguration_WhenOutboundHttpHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["OpenId:OutboundHttp:Timeout"] = "00:00:10" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<OutboundHttpOptions>>().Value
        );

        Assert.Contains("'OpenId:OutboundHttp'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Timeout'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenEndedSessionTerminationConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:EndedSessionTermination:Interval"] = "00:05:00",
            }
        );

        var options = serviceProvider
            .GetRequiredService<IOptions<EndedSessionTerminationOptions>>()
            .Value;

        Assert.Equal(TimeSpan.FromMinutes(5), options.Interval);
    }

    [Fact]
    public void AddConfiguration_WhenEndedSessionTerminationHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:EndedSessionTermination:PruneInterval"] = "00:05:00",
            }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<EndedSessionTerminationOptions>>().Value
        );

        Assert.Contains(
            "'OpenId:EndedSessionTermination'",
            exception.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("'PruneInterval'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_WhenTenantUsageConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantUsage:FlushInterval"] = "00:00:30",
                ["OpenId:TenantUsage:Retention"] = "30.00:00:00",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<TenantUsageOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(30), options.FlushInterval);
        Assert.Equal(TimeSpan.FromDays(30), options.Retention);
    }

    [Fact]
    public void AddConfiguration_WhenInProcessJobDispatcherConfigured_BindsIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["OpenId:InProcessJobDispatcher:QueueCapacity"] = "64",
                ["OpenId:InProcessJobDispatcher:FullMode"] = "DropOldest",
                ["OpenId:InProcessJobDispatcher:MaxConcurrentJobs"] = "4",
            }
        );

        var options = serviceProvider
            .GetRequiredService<IOptions<InProcessJobDispatcherOptions>>()
            .Value;

        Assert.Equal(64, options.QueueCapacity);
        Assert.Equal(BoundedChannelFullMode.DropOldest, options.FullMode);
        Assert.Equal(4, options.MaxConcurrentJobs);
    }

    [Fact]
    public void AddConfiguration_WhenInProcessJobDispatcherHasUnknownKey_Throws()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?> { ["OpenId:InProcessJobDispatcher:Capacity"] = "64" }
        );

        var exception = Assert.Throws<InvalidOperationException>(() =>
            serviceProvider.GetRequiredService<IOptions<InProcessJobDispatcherOptions>>().Value
        );

        Assert.Contains(
            "'OpenId:InProcessJobDispatcher'",
            exception.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("'Capacity'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddConfiguration_DoesNotRegisterBootstrapAdmin()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["BootstrapAdmin:ClientId"] = "bootstrap",
                    ["BootstrapAdmin:ClientSecret"] = "c2VjcmV0",
                }
            )
            .Build();
        var serviceCollection = new ServiceCollection();
        var builder = CreateStrictMock<IIdentityServerBuilder>();
        builder.Setup(x => x.ServiceCollection).Returns(serviceCollection).Verifiable();
        SetupLibraryBuilders(builder, serviceCollection);

        builder.Object.AddConfiguration(configuration);

        Assert.DoesNotContain(
            serviceCollection,
            descriptor => descriptor.ImplementationType == typeof(BootstrapAdminSeedHandler)
        );
        using var serviceProvider = serviceCollection.BuildServiceProvider();
        var options = serviceProvider.GetRequiredService<IOptions<BootstrapAdminOptions>>().Value;
        Assert.False(options.IsEnabled);
    }

    [Fact]
    public void AddConfiguration_WhenSectionNameSpecified_BindsEverySubsectionFromIt()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["Identity:TenantResolution:StaticSingle:TenantId"] = "acme",
                ["Identity:MutualTls:CertificateHeaderName"] = "X-Client-Cert",
                ["OpenId:Unrelated"] = "ignored",
            },
            sectionName: "Identity"
        );

        var openIdOptions = serviceProvider.GetRequiredService<IOptions<OpenIdOptions>>().Value;
        var tenantResolutionOptions = serviceProvider
            .GetRequiredService<IOptions<TenantResolutionOptions>>()
            .Value;
        var mutualTlsOptions = serviceProvider
            .GetRequiredService<IOptions<MutualTlsForwardingOptions>>()
            .Value;

        Assert.Equal("Identity:Platform:Settings", openIdOptions.Platform.Settings?.Path);
        Assert.Equal("acme", tenantResolutionOptions.StaticSingle?.TenantId);
        Assert.Equal("X-Client-Cert", mutualTlsOptions.CertificateHeaderName);
    }

    [Fact]
    public async Task AddConfiguration_WhenHostStartsWithUnknownKey_FailsToStart()
    {
        // The shape the reference host once shipped. Strict binding alone would only throw on first use; the host must
        // refuse to start instead.
        // The provider has no setup: the strict mock proves the warmup never runs for an invalid configuration.
        using var host = BuildHost(
            new Dictionary<string, string?> { ["OpenId:Tenant:Mode"] = "StaticSingle" },
            out _
        );

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.StartAsync()
        );

        Assert.Contains("'OpenId:Tenant'", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddConfiguration_WhenHostStartsWithValidConfiguration_Starts()
    {
        using var host = BuildHost(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantResolution:StrategyCode"] = "StaticSingle",
                ["OpenId:TenantResolution:StaticSingle:TenantPath"] = "/",
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["Cell:Name"] = "local",
                ["Cell:Region"] = "local",
                ["Cell:Kind"] = "shared",
                ["Cell:IsControlPlane"] = "true",
            },
            out var secretProtectorProvider
        );

        // The warmup that AddConfiguration registers loads the protector of the server when the host starts.
        secretProtectorProvider
            .Setup(x =>
                x.GetProtectorAsync(
                    SecretOwner.Platform,
                    It.Is<IReadOnlyCollection<string>>(values => values.Count == 0),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(new ValueTask<ISecretProtector>(CreateStrictMock<ISecretProtector>().Object))
            .Verifiable();

        await host.StartAsync();
        await host.StopAsync();
    }

    [Fact]
    public async Task AddConfiguration_WhenRemoteKeyProviderSectionsArePresent_RegistersEachProviderAndStarts()
    {
        using var host = BuildHost(
            new Dictionary<string, string?>
            {
                ["OpenId:TenantResolution:StrategyCode"] = "StaticSingle",
                ["OpenId:TenantResolution:StaticSingle:TenantPath"] = "/",
                ["SecretProtection:RootKeyProvider"] = "ephemeral",
                ["Cell:Name"] = "local",
                ["Cell:Region"] = "local",
                ["Cell:Kind"] = "shared",
                ["Cell:IsControlPlane"] = "true",
                ["SecretProtection:RemoteKeyProviders:AwsKms:Region"] = "us-west-2",
                ["SecretProtection:RemoteKeyProviders:AwsKms:TagPrefix"] = "ncode-identity",
                ["SecretProtection:RemoteKeyProviders:AzureKeyVault:VaultUri"] =
                    "https://contoso.vault.azure.net",
                ["SecretProtection:RemoteKeyProviders:AzureKeyVault:TagPrefix"] = "ncode-identity",
                ["SecretProtection:RemoteKeyProviders:GoogleCloudKms:KeyRing"] =
                    "projects/p/locations/l/keyRings/r",
                ["SecretProtection:RemoteKeyProviders:GoogleCloudKms:LabelPrefix"] =
                    "ncode-identity",
            },
            out var secretProtectorProvider
        );

        // The warmup that AddConfiguration registers loads the protector of the server when the host starts.
        secretProtectorProvider
            .Setup(x =>
                x.GetProtectorAsync(
                    SecretOwner.Platform,
                    It.Is<IReadOnlyCollection<string>>(values => values.Count == 0),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(new ValueTask<ISecretProtector>(CreateStrictMock<ISecretProtector>().Object))
            .Verifiable();

        await host.StartAsync();

        var awsRegion = host
            .Services.GetRequiredService<IOptions<AwsKmsRemoteKeyProviderOptions>>()
            .Value.Region;
        var azureVaultUri = host
            .Services.GetRequiredService<IOptions<AzureKeyVaultRemoteKeyProviderOptions>>()
            .Value.VaultUri;
        var googleKeyRing = host
            .Services.GetRequiredService<IOptions<GoogleCloudKmsRemoteKeyProviderOptions>>()
            .Value.KeyRing;
        Assert.Equal("us-west-2", awsRegion);
        Assert.Equal("https://contoso.vault.azure.net", azureVaultUri);
        Assert.Equal("projects/p/locations/l/keyRings/r", googleKeyRing);

        await host.StopAsync();
    }

    [Fact]
    public void AddConfiguration_RegistersTheKeyWrapperOfEveryKeyManagementService()
    {
        var serviceCollection = ConfigureServiceCollection(new Dictionary<string, string?>());

        Assert.Contains(
            serviceCollection,
            x => x.ServiceType == typeof(IConfigureOptions<AwsKmsKeyWrapperOptions>)
        );
        Assert.Contains(
            serviceCollection,
            x => x.ServiceType == typeof(IConfigureOptions<AzureKeyVaultKeyWrapperOptions>)
        );
        Assert.Contains(
            serviceCollection,
            x => x.ServiceType == typeof(IConfigureOptions<GoogleCloudKmsKeyWrapperOptions>)
        );
    }

    [Fact]
    public void AddConfiguration_WhenNoRemoteKeyProviderSectionIsPresent_RegistersNoRemoteKeyProvider()
    {
        var serviceCollection = ConfigureServiceCollection(new Dictionary<string, string?>());

        Assert.DoesNotContain(serviceCollection, x => x.ServiceType == typeof(IRemoteKeyProvider));
    }

    [Fact]
    public void AddConfiguration_WhenDirectoryUrlIsSet_RegistersTheRemoteTenantDirectory()
    {
        var localDirectory = CreateStrictMock<ITenantDirectory>();

        var serviceCollection = ConfigureServiceCollection(
            new Dictionary<string, string?>
            {
                ["Directory:Url"] = "https://directory.example",
                ["Directory:ClientId"] = "cell-eu-1",
                ["Directory:KeyRing"] = "cell-client",
            },
            configureServices: services => services.AddSingleton(localDirectory.Object)
        );

        var descriptor = Assert.Single(
            serviceCollection,
            x => x.ServiceType == typeof(ITenantDirectory)
        );
        Assert.Equal("RemoteTenantDirectory", descriptor.ImplementationType?.Name);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
    }

    [Fact]
    public void AddConfiguration_WhenDirectoryUrlIsNotSet_KeepsTheLocalTenantDirectory()
    {
        var localDirectory = CreateStrictMock<ITenantDirectory>();

        var serviceCollection = ConfigureServiceCollection(
            new Dictionary<string, string?>(),
            configureServices: services => services.AddSingleton(localDirectory.Object)
        );

        var descriptor = Assert.Single(
            serviceCollection,
            x => x.ServiceType == typeof(ITenantDirectory)
        );
        Assert.Same(localDirectory.Object, descriptor.ImplementationInstance);
        Assert.DoesNotContain(
            serviceCollection,
            x => x.ImplementationType?.Name == "RemoteTenantDirectory"
        );
    }

    [Fact]
    public void AddConfiguration_WhenKeyRingsAreConfigured_RegistersEachRingAsAKeyedProvider()
    {
        var serviceCollection = ConfigureServiceCollection(
            new Dictionary<string, string?>
            {
                ["KeyRings:cell-client:PemFiles:0"] = "/etc/ncode-identity/cell-client.pem",
            }
        );

        Assert.Single(
            serviceCollection,
            x =>
                x.ServiceType == typeof(ISecretKeyCollectionProvider)
                && x.IsKeyedService
                && Equals(x.ServiceKey, "cell-client")
        );
    }

    [Fact]
    public void AddConfiguration_WhenTheCellIsConfigured_MakesItsNameTheSharedStateDeployment()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["Cell:Name"] = "eu-1",
                ["Cell:Region"] = "eu",
                ["Cell:IsControlPlane"] = "true",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<SharedStateOptions>>().Value;

        Assert.Equal("eu-1", options.Deployment);
    }

    [Fact]
    public void AddConfiguration_WhenTheCellNamesCloudRegions_MakesThemTheKeyResidency()
    {
        using var serviceProvider = BuildConfiguredServiceProvider(
            new Dictionary<string, string?>
            {
                ["Cell:Name"] = "eu-1",
                ["Cell:Region"] = "eu",
                ["Cell:IsControlPlane"] = "true",
                ["Cell:CloudRegions:0"] = "eu-west-1",
                ["Cell:CloudRegions:1"] = "eu-central-1",
            }
        );

        var options = serviceProvider.GetRequiredService<IOptions<KeyResidencyOptions>>().Value;

        Assert.Equal(["eu-west-1", "eu-central-1"], options.CloudRegions);
    }

    private IHost BuildHost(
        Dictionary<string, string?> configurationData,
        out Mock<ISecretProtectorProvider> secretProtectorProvider
    )
    {
        var hostBuilder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        hostBuilder.Configuration.AddInMemoryCollection(configurationData);

        // A real host composes the provider through AddIdentityServer; this bare host supplies a strict stand-in.
        secretProtectorProvider = CreateStrictMock<ISecretProtectorProvider>();
        hostBuilder.Services.AddSingleton(secretProtectorProvider.Object);

        // A started host reads its Data Protection key ring, which would otherwise be the machine's key directory.
        hostBuilder.Services.Configure<KeyManagementOptions>(options =>
            options.XmlRepository = new InMemoryXmlRepository()
        );

        var builder = CreateStrictMock<IIdentityServerBuilder>();
        builder.Setup(x => x.ServiceCollection).Returns(hostBuilder.Services).Verifiable();
        SetupLibraryBuilders(builder, hostBuilder.Services);

        builder.Object.AddConfiguration(hostBuilder.Configuration);

        return hostBuilder.Build();
    }

    private ServiceCollection ConfigureServiceCollection(
        Dictionary<string, string?> configurationData,
        string? sectionName = null,
        Action<IServiceCollection>? configureServices = null
    )
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configurationData)
            .Build();

        var serviceCollection = new ServiceCollection();
        configureServices?.Invoke(serviceCollection);

        var builder = CreateStrictMock<IIdentityServerBuilder>();
        builder.Setup(x => x.ServiceCollection).Returns(serviceCollection).Verifiable();
        SetupLibraryBuilders(builder, serviceCollection);

        var result = builder.Object.AddConfiguration(configuration, sectionName);
        Assert.Same(builder.Object, result);

        return serviceCollection;
    }

    private static void SetupLibraryBuilders(
        Mock<IIdentityServerBuilder> builder,
        IServiceCollection serviceCollection
    )
    {
        var secretsLibraryBuilder = serviceCollection.AddSecretsLibrary();
        var openIdClientLibraryBuilder = secretsLibraryBuilder
            .AddJoseLibrary()
            .AddJwtLibrary()
            .AddOpenIdClientLibrary();
        var secretPersistenceLibraryBuilder = new ServiceBuilder<SecretPersistenceLibrary>(
            serviceCollection
        );

        builder.Setup(x => x.SecretsLibraryBuilder).Returns(secretsLibraryBuilder).Verifiable();
        builder
            .Setup(x => x.OpenIdClientLibraryBuilder)
            .Returns(openIdClientLibraryBuilder)
            .Verifiable();
        builder
            .Setup(x => x.SecretPersistenceLibraryBuilder)
            .Returns(secretPersistenceLibraryBuilder)
            .Verifiable();
    }

    private ServiceProvider BuildConfiguredServiceProvider(
        Dictionary<string, string?> configurationData,
        string? sectionName = null
    ) => ConfigureServiceCollection(configurationData, sectionName).BuildServiceProvider();

    #endregion

    #region AddFrontendBootstrap Tests

    [Fact]
    public void AddFrontendBootstrap_BindsOptionsFromDefaultSection()
    {
        var options = ResolveOptions(
            new Dictionary<string, string?>
            {
                ["Frontend:ClientId"] = "spa",
                ["Frontend:Issuer"] = "https://issuer.example",
                ["Frontend:Features:dcr"] = "true",
                ["Frontend:Branding:DisplayName"] = "Acme",
            }
        );

        Assert.Equal("spa", options.ClientId);
        Assert.Equal("https://issuer.example", options.Issuer);
        Assert.True(options.Features["dcr"]);
        Assert.Equal("Acme", options.Branding?.DisplayName);
    }

    [Fact]
    public void AddFrontendBootstrap_BindsOptionsFromCustomSection()
    {
        var options = ResolveOptions(
            new Dictionary<string, string?> { ["Ui:ClientId"] = "custom-spa" },
            sectionName: "Ui"
        );

        Assert.Equal("custom-spa", options.ClientId);
    }

    [Fact]
    public void AddFrontendBootstrap_AppliesConfigureOverrideAfterBinding()
    {
        var options = ResolveOptions(
            new Dictionary<string, string?> { ["Frontend:ClientId"] = "from-config" },
            configureOptions: o => o.ClientId = "from-code"
        );

        Assert.Equal("from-code", options.ClientId);
    }

    [Fact]
    public void AddFrontendBootstrap_WhenSectionHasUnknownKey_Throws()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            ResolveOptions(new Dictionary<string, string?> { ["Frontend:ClientID2"] = "spa" })
        );

        Assert.Contains("'Frontend'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'ClientID2'", exception.Message, StringComparison.Ordinal);
    }

    private FrontendBootstrapOptions ResolveOptions(
        Dictionary<string, string?> configurationData,
        string? sectionName = null,
        Action<FrontendBootstrapOptions>? configureOptions = null
    )
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configurationData)
            .Build();

        var serviceCollection = new ServiceCollection();
        var builder = CreateStrictMock<IIdentityServerBuilder>();
        builder.Setup(x => x.ServiceCollection).Returns(serviceCollection).Verifiable();

        var result = builder.Object.AddFrontendBootstrap(
            configuration,
            sectionName,
            configureOptions
        );
        Assert.Same(builder.Object, result);

        using var serviceProvider = serviceCollection.BuildServiceProvider();
        return serviceProvider.GetRequiredService<IOptions<FrontendBootstrapOptions>>().Value;
    }

    #endregion

    // A key ring repository that keeps its elements in memory, so a started host never reads the machine's key
    // directory. It hands out copies, as a database would.
    private sealed class InMemoryXmlRepository : IXmlRepository
    {
        private List<XElement> Elements { get; } = [];

        public IReadOnlyCollection<XElement> GetAllElements() =>
            Elements.Select(element => new XElement(element)).ToList();

        public void StoreElement(XElement element, string friendlyName) =>
            Elements.Add(new XElement(element));
    }
}
