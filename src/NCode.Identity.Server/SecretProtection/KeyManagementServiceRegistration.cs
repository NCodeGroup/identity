// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Configuration;
using NCode.Identity.Secrets.AwsKms;
using NCode.Identity.Secrets.AzureKeyVault;
using NCode.Identity.Secrets.GoogleCloudKms;
using NCode.Jose.Secrets.AwsKms;
using NCode.Jose.Secrets.AzureKeyVault;
using NCode.Jose.Secrets.GoogleCloudKms;

namespace NCode.Identity.Server.SecretProtection;

/// <summary>
/// Registers the key management service adapters: each one's key wrapper and, when its configuration section exists,
/// its remote key provider.
/// </summary>
// See ADR-1542.
internal static class KeyManagementServiceRegistration
{
    /// <summary>
    /// Registers the AWS KMS, Azure Key Vault and Google Cloud KMS key wrappers and each one's remote key provider.
    /// Each key wrapper is inert until <c>SecretProtection:RootKeyProvider</c> or an owner selects it, and each remote
    /// key provider is registered when its <c>SecretProtection:RemoteKeyProviders:&lt;Vendor&gt;</c> section exists.
    /// The AWS and Google key wrappers apply the cell's key residency to both roles.
    /// </summary>
    /// <param name="builder">The <see cref="IIdentityServerBuilder"/> whose services are configured.</param>
    /// <param name="configuration">The <see cref="IConfiguration"/> that holds the <c>SecretProtection</c>
    /// section.</param>
    public static void AddKeyManagementServices(
        IIdentityServerBuilder builder,
        IConfiguration configuration
    )
    {
        builder
            .SecretPersistenceLibraryBuilder.AddAwsKmsKeyWrapper(configuration)
            .AddAzureKeyVaultKeyWrapper(configuration)
            .AddGoogleCloudKmsKeyWrapper(configuration);

        builder
            .SecretsLibraryBuilder.AddAwsKmsRemoteKeyProviderIfConfigured(configuration)
            .AddAzureKeyVaultRemoteKeyProviderIfConfigured(configuration)
            .AddGoogleCloudKmsRemoteKeyProviderIfConfigured(configuration);
    }
}
