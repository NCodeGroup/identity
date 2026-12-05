// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NCode.Identity.Registration;
using NCode.LiveCollections;
using NCode.LiveCollections.PeriodicPolling;

namespace NCode.Identity.Settings.Tests;

public class DefaultRegistrationTests
{
    #region Helpers

    private static void AssertSingleton<TService, TImplementation>(
        IServiceCollection serviceCollection
    )
    {
        var descriptor = Assert.Single(serviceCollection, x => x.ServiceType == typeof(TService));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Equal(typeof(TImplementation), descriptor.ImplementationType);
    }

    #endregion

    #region AddSettingsLibrary Tests

    [Fact]
    public void AddSettingsLibrary_Always_ReturnsTheMarkerBuilder()
    {
        var serviceCollection = new ServiceCollection();

        var builder = serviceCollection.AddSettingsLibrary();

        Assert.IsAssignableFrom<IServiceBuilder<SettingsLibrary>>(builder);
        Assert.Same(serviceCollection, builder.ServiceCollection);
    }

    [Fact]
    public void AddSettingsLibrary_Always_RegistersTheLibraryServices()
    {
        var serviceCollection = new ServiceCollection();

        serviceCollection.AddSettingsLibrary();

        AssertSingleton<
            ISettingDescriptorCollectionProvider,
            DefaultSettingDescriptorCollectionProvider
        >(serviceCollection);
        AssertSingleton<ISettingScopeCollectionProvider, DefaultSettingScopeCollectionProvider>(
            serviceCollection
        );
        AssertSingleton<
            IReadOnlySettingCollectionProviderFactory,
            DefaultReadOnlySettingCollectionProviderFactory
        >(serviceCollection);
        AssertSingleton<ISettingCollectionFactory, DefaultSettingCollectionFactory>(
            serviceCollection
        );
        AssertSingleton<ISettingSerializer, DefaultSettingSerializer>(serviceCollection);
    }

    [Fact]
    public void AddSettingsLibrary_WhenCalledTwice_Throws()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSettingsLibrary();

        Assert.Throws<InvalidOperationException>(() => serviceCollection.AddSettingsLibrary());

        Assert.Single(serviceCollection, x => x.ServiceType == typeof(ISettingSerializer));
    }

    [Fact]
    public async Task AddSettingsLibrary_WithTimeProviderRegistered_PollsOnThatTimeProvider()
    {
        var timeProvider = new FakeTimeProvider();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton<TimeProvider>(timeProvider);
        serviceCollection.AddSettingsLibrary();
        await using var serviceProvider = serviceCollection.BuildServiceProvider();
        var dataSourceFactory = serviceProvider.GetRequiredService<ICollectionDataSourceFactory>();
        var refreshed = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        await using var dataSource = dataSourceFactory.CreatePeriodicPolling<
            string,
            TaskCompletionSource
        >(
            refreshed,
            [],
            TimeSpan.FromMinutes(5),
            static (state, _, _) =>
            {
                state.TrySetResult();
                return ValueTask.FromResult(RefreshCollectionResultFactory.Unchanged<string>());
            }
        );
        timeProvider.Advance(TimeSpan.FromMinutes(5));
        await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    #endregion
}
