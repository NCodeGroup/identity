// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NCode.Collections.Providers;
using NCode.Extensions.DataProtection;
using NCode.Identity.Registration;
using NCode.Identity.Secrets.Collections;
using NCode.Identity.Secrets.KeyMaterial;
using NCode.Identity.Secrets.Keys;
using NCode.Identity.Secrets.KeyTypes;
using NCode.Identity.Secrets.RemoteKeys;

namespace NCode.Identity.Secrets;

/// <summary>
/// Provides extension methods for <see cref="IServiceCollection"/> to register services required for managing identity
/// secrets and cryptographic keys.
/// </summary>
/// <remarks>
/// <para>
/// This class provides the entry point for configuring the Identity Secrets library, which manages cryptographic secret
/// keys used for signing, encryption, and other security operations.
/// </para>
/// </remarks>
[PublicAPI]
public static class DefaultRegistration
{
    /// <param name="serviceCollection">The <see cref="IServiceCollection"/> to add services to.</param>
    extension(IServiceCollection serviceCollection)
    {
        /// <summary>
        /// Registers all services required for the Identity Secrets library.
        /// </summary>
        /// <returns>An <see cref="IServiceBuilder{T}"/> for <see cref="SecretsLibrary"/> that can be used to further
        /// configure secrets-related services, such as adding persistence support.</returns>
        /// <remarks>
        /// <para>
        /// This method registers the following services:
        /// </para>
        /// <list type="bullet">
        /// <item><description><see cref="IDataProtectorFactory{T}"/> for <see cref="SecretKey"/> - Uses
        /// <see cref="DefaultSecretKeyDataProtectorFactory"/> with ephemeral, process-local keys.</description></item>
        /// <item><description><see cref="ISecretKeyCollectionProvider"/> - Provides access to collections of secret
        /// keys.</description></item>
        /// <item><description><see cref="ISecretKeyCollectionProviderFactory"/> - Factory for creating secret key
        /// collection providers.</description></item>
        /// <item><description><see cref="ISecretKeyFactory"/> - Factory for creating individual secret
        /// keys.</description></item>
        /// <item><description><see cref="ISecretKeyCollectionFactory"/> - Factory for creating secret key
        /// collections.</description></item>
        /// <item><description><see cref="IRemoteKeyDescriptorCatalog"/> - Lookup over the described remote key
        /// providers and signing algorithm rows.</description></item>
        /// <item><description><see cref="IRemoteKeyProviderCatalog"/> - Lookup over the registered remote key
        /// providers.</description></item>
        /// <item><description><see cref="IRemoteKeyResolver"/> - Resolves the provider and the row of a remote key and
        /// reads its public half.</description></item>
        /// </list>
        /// <para>
        /// The library registers no host Data Protection key ring: it protects key material in memory under its own
        /// ephemeral provider, so a host that composes only the secrets library and the libraries built on it starts
        /// without one. A library that protects data under the host's key ring registers Data Protection itself.
        /// </para>
        /// <para>
        /// Services are registered using <c>TryAddSingleton</c> semantics where applicable, meaning existing
        /// registrations will not be overwritten.
        /// </para>
        /// </remarks>
        public IServiceBuilder<SecretsLibrary> AddSecretsLibrary()
        {
            var builder = serviceCollection.NewBuilder<SecretsLibrary>();

            serviceCollection.AddCollectionProviders();

            // The key-type descriptors log through ILogger<T>, so the library registers logging itself and composes
            // without the host having registered it first; AddLogging is idempotent.
            serviceCollection.AddLogging();

            // Key material is protected in memory under the library's own ephemeral provider, so the library
            // registers no host Data Protection key ring (ADR-1069).
            serviceCollection.AddDataProtectorFactory<
                SecretKey,
                DefaultSecretKeyDataProtectorFactory
            >();

            // A key's private material is protected in memory under a key made once per process; a protector the
            // host registers first is kept (ADR-1540).
            serviceCollection.TryAddSingleton<
                ISecretKeyMaterialProtector,
                DefaultSecretKeyMaterialProtector
            >();

            serviceCollection.TryAddSingleton<
                ISecretKeyCollectionProvider,
                DefaultSecretKeyCollectionProvider
            >();

            serviceCollection.TryAddSingleton<
                ISecretKeyCollectionProviderFactory,
                DefaultSecretKeyCollectionProviderFactory
            >();

            serviceCollection.TryAddSingleton<ISecretKeyFactory, DefaultSecretKeyFactory>();

            serviceCollection.TryAddSingleton<
                ISecretKeyCollectionFactory,
                DefaultSecretKeyCollectionFactory
            >();

            // The secret key-type catalog is the single source of truth for the key-type taxonomy and
            // capabilities (ADR-1067); applications can register additional descriptors to support more types.
            serviceCollection.TryAddSingleton<ISecretKeyTypeCatalog, DefaultSecretKeyTypeCatalog>();

            // The elliptic-curve catalog is the single source of truth for supported curves (ADR-1068);
            // applications can register additional EccCurveSpecification services to support more curves.
            serviceCollection.TryAddSingleton<IEccCurveCatalog, DefaultEccCurveCatalog>();

            // The remote key descriptor catalog holds the provider descriptors and the rows of the
            // IRemoteKeyDescriptorSource services, and the remote key provider catalog holds the registered
            // IRemoteKeyProvider services (ADR-1471, ADR-1474).
            serviceCollection.TryAddSingleton<
                IRemoteKeyDescriptorCatalog,
                DefaultRemoteKeyDescriptorCatalog
            >();
            serviceCollection.TryAddSingleton<
                IRemoteKeyProviderCatalog,
                DefaultRemoteKeyProviderCatalog
            >();

            // The remote key resolver reads a key's public half and creates the remote key for the secret generator,
            // the serializer and every key ring (ADR-1479).
            serviceCollection.TryAddSingleton<IRemoteKeyResolver, DefaultRemoteKeyResolver>();

            var symmetricDescriptor = ServiceDescriptor.Singleton<
                ISecretKeyTypeDescriptor,
                SymmetricSecretKeyTypeDescriptor
            >();
            serviceCollection.TryAddEnumerable(symmetricDescriptor);
            var rsaDescriptor = ServiceDescriptor.Singleton<
                ISecretKeyTypeDescriptor,
                RsaSecretKeyTypeDescriptor
            >();
            serviceCollection.TryAddEnumerable(rsaDescriptor);
            // The AKP (Algorithm Key Pair) descriptor backs post-quantum ML-DSA (FIPS 204 / RFC 9964) keys.
            var akpDescriptor = ServiceDescriptor.Singleton<
                ISecretKeyTypeDescriptor,
                AkpSecretKeyTypeDescriptor
            >();
            serviceCollection.TryAddEnumerable(akpDescriptor);
            var eccDescriptor = ServiceDescriptor.Singleton<
                ISecretKeyTypeDescriptor,
                EccSecretKeyTypeDescriptor
            >();
            serviceCollection.TryAddEnumerable(eccDescriptor);

            return builder;
        }
    }
}
