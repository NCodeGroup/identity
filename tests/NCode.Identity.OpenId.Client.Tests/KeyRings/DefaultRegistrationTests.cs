// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Identity.OpenId.Client.KeyRings;
using NCode.Identity.OpenId.Client.Options;
using NCode.Identity.Registration;
using NCode.Jose;
using NCode.Jose.Secrets;
using NCode.Jose.Secrets.Collections;
using NCode.Jose.Secrets.RemoteKeys;
using NCode.Registration;
using Xunit;

namespace NCode.Identity.OpenId.Client.Tests.KeyRings;

public sealed class DefaultRegistrationTests : BaseTests, IAsyncLifetime
{
    private const string SectionPath = "KeyRings";

    private DirectoryInfo KeysDirectory { get; } = Directory.CreateTempSubdirectory("client-keys-");

    private FakeRemoteKeyProvider RemoteKeyProvider { get; } = new();

    private ServiceCollection ServiceCollection { get; } = new();

    private ServiceProvider? Provider { get; set; }

    public DefaultRegistrationTests()
    {
        ServiceCollection.AddLogging();
        ServiceCollection.AddSecretsLibrary().AddJoseLibrary();
        ServiceCollection.AddSingleton<IRemoteKeyProvider>(RemoteKeyProvider);
        ServiceCollection.AddSingleton<IRemoteKeyDescriptorSource>(RemoteKeyProvider);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (Provider is not null)
            await Provider.DisposeAsync();

        RemoteKeyProvider.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            KeysDirectory.Delete(true);

        base.Dispose(disposing);
    }

    private void WriteEcPem(string fileName)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(
            Path.Combine(KeysDirectory.FullName, fileName),
            key.ExportPkcs8PrivateKeyPem(),
            SecureEncoding.UTF8
        );
    }

    private IConfiguration CreateSection(params string[] ringNames)
    {
        var values = new Dictionary<string, string?>();
        foreach (var ringName in ringNames)
        {
            WriteEcPem($"{ringName}-key.pem");
            values[$"{SectionPath}:{ringName}:PemFiles:0"] = $"{ringName}-key.pem";
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private ServiceProvider BuildProvider()
    {
        var mockEnvironment = CreateStrictMock<IHostEnvironment>();
        mockEnvironment.Setup(x => x.ContentRootPath).Returns(KeysDirectory.FullName).Verifiable();
        ServiceCollection.AddSingleton(mockEnvironment.Object);

        Provider = ServiceCollection.BuildServiceProvider();
        return Provider;
    }

    #region AddOpenIdClientKeyRings Tests

    [Fact]
    public async Task AddOpenIdClientKeyRings_WithTwoKeyRings_RegistersAKeyedProviderForEach()
    {
        ServiceCollection
            .NewBuilder<OpenIdClientLibrary>()
            .AddOpenIdClientKeyRings(CreateSection("alpha", "beta"));
        var provider = BuildProvider();

        var loader = provider.GetServices<IHostedService>().OfType<ClientKeyRingLoader>().Single();
        await loader.StartingAsync(CancellationToken.None);
        var alpha = provider.GetRequiredKeyedService<ISecretKeyCollectionProvider>("alpha");
        var beta = provider.GetRequiredKeyedService<ISecretKeyCollectionProvider>("beta");

        Assert.NotSame(alpha, beta);
        Assert.Equal("alpha-key", Assert.Single(alpha.Collection).KeyId);
        Assert.Equal("beta-key", Assert.Single(beta.Collection).KeyId);
    }

    [Fact]
    public async Task AddOpenIdClientKeyRings_WithAKeyRing_RegistersTheLoaderAsAStartupPrerequisite()
    {
        ServiceCollection
            .NewBuilder<OpenIdClientLibrary>()
            .AddOpenIdClientKeyRings(CreateSection("alpha"));
        var provider = BuildProvider();

        var prerequisite = Assert.Single(provider.GetServices<IStartupPrerequisite>());
        var hostedLoader = provider
            .GetServices<IHostedService>()
            .OfType<ClientKeyRingLoader>()
            .Single();
        Assert.Same(hostedLoader, prerequisite);

        await prerequisite.PrepareAsync(CancellationToken.None);
        var alpha = provider.GetRequiredKeyedService<ISecretKeyCollectionProvider>("alpha");
        Assert.Equal("alpha-key", Assert.Single(alpha.Collection).KeyId);
    }

    [Fact]
    public void AddOpenIdClientKeyRings_WithAKeyRing_BindsTheSectionPath()
    {
        ServiceCollection
            .NewBuilder<OpenIdClientLibrary>()
            .AddOpenIdClientKeyRings(CreateSection("alpha"));
        var provider = BuildProvider();

        var options = provider.GetRequiredService<IOptions<ClientKeyRingsOptions>>().Value;

        Assert.Equal(SectionPath, options.SectionPath);
        Assert.Equal(["alpha"], options.KeyRings.Keys);
        Assert.Equal(["alpha-key.pem"], options.KeyRings["alpha"].PemFiles);
    }

    [Fact]
    public void AddOpenIdClientKeyRings_WhenResolvedBeforeTheHostStarts_ThrowsNamingTheKeyRing()
    {
        ServiceCollection
            .NewBuilder<OpenIdClientLibrary>()
            .AddOpenIdClientKeyRings(CreateSection("alpha"));
        var provider = BuildProvider();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredKeyedService<ISecretKeyCollectionProvider>("alpha")
        );

        Assert.Contains("'alpha'", exception.Message);
        Assert.Contains($"'{SectionPath}'", exception.Message);
    }

    [Fact]
    public void AddOpenIdClientKeyRings_WithANameAlreadyRegistered_FailsValidationNamingTheKeyRing()
    {
        var builder = ServiceCollection.NewBuilder<OpenIdClientLibrary>();
        var firstSection = CreateSection("alpha");
        var secondSection = CreateSection("alpha");
        builder.AddOpenIdClientKeyRings(firstSection);
        builder.AddOpenIdClientKeyRings(secondSection);
        var provider = BuildProvider();
        var options = provider.GetRequiredService<IOptions<ClientKeyRingsOptions>>();

        var exception = Assert.Throws<OptionsValidationException>(() => options.Value);

        Assert.Contains(
            $"{SectionPath}:alpha names a key ring that a keyed ISecretKeyCollectionProvider already provides",
            exception.Message
        );
    }

    [Fact]
    public void AddOpenIdClientKeyRings_WithANameRegisteredAsAKeyedProvider_FailsValidationAndKeepsTheRegisteredProvider()
    {
        ServiceCollection.AddKeyedSingleton<ISecretKeyCollectionProvider>(
            "alpha",
            (_, _) => throw new NotSupportedException()
        );
        var builder = ServiceCollection.NewBuilder<OpenIdClientLibrary>();
        var section = CreateSection("alpha");
        builder.AddOpenIdClientKeyRings(section);
        var provider = BuildProvider();
        var options = provider.GetRequiredService<IOptions<ClientKeyRingsOptions>>();

        var exception = Assert.Throws<OptionsValidationException>(() => options.Value);

        Assert.Contains(
            $"{SectionPath}:alpha names a key ring that a keyed ISecretKeyCollectionProvider already provides",
            exception.Message
        );
        Assert.Throws<NotSupportedException>(() =>
            provider.GetRequiredKeyedService<ISecretKeyCollectionProvider>("alpha")
        );
    }

    [Fact]
    public void AddOpenIdClientKeyRings_WithAKeyRingOutsideTheKeyRingsSection_LoadsNone()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["Other:alpha:PemFiles:0"] = "alpha-key.pem" }
            )
            .Build();
        ServiceCollection.NewBuilder<OpenIdClientLibrary>().AddOpenIdClientKeyRings(configuration);
        // No key ring is configured, so nothing reads the host environment's content root.
        ServiceCollection.AddSingleton(CreateStrictMock<IHostEnvironment>().Object);
        Provider = ServiceCollection.BuildServiceProvider();
        var provider = Provider;

        var options = provider.GetRequiredService<IOptions<ClientKeyRingsOptions>>().Value;

        Assert.Empty(options.KeyRings);
    }

    #endregion
}
