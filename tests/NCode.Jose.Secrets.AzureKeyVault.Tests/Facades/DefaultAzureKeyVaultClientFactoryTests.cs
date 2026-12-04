// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using NCode.Identity.Secrets.AzureKeyVault.Facades;
using Xunit;

namespace NCode.Identity.Secrets.AzureKeyVault.Tests.Facades;

public class DefaultAzureKeyVaultClientFactoryTests
{
    private const string KeyId = "https://contoso.vault.azure.net/keys/ncode-identity-root";

    private const string KeyVersionId = KeyId + "/0123456789abcdef0123456789abcdef";

    private static Uri VaultUri { get; } = new("https://contoso.vault.azure.net");

    private static Uri OtherVaultUri { get; } = new("https://fabrikam.vault.azure.net");

    private static DefaultAzureKeyVaultClientFactory CreateFactory() => new();

    // The client that the operation receives, which the factory hands out for the key.
    private static async ValueTask<CryptographyClient> GetClientAsync(
        DefaultAzureKeyVaultClientFactory factory,
        string keyId,
        CancellationToken cancellationToken
    ) =>
        await factory.ExecuteAsync(
            keyId,
            (client, _) => ValueTask.FromResult(client),
            cancellationToken
        );

    #region ExecuteAsync Tests

    [Fact]
    public async Task ExecuteAsync_KeyVersionId_RunsOperationsWithTheSameClient()
    {
        var factory = CreateFactory();

        var first = await GetClientAsync(factory, KeyVersionId, CancellationToken.None);
        var second = await GetClientAsync(factory, KeyVersionId, CancellationToken.None);

        Assert.Same(first, second);
    }

    [Fact]
    public async Task ExecuteAsync_VersionlessKeyId_RunsOperationsWithNewClients()
    {
        var factory = CreateFactory();

        var first = await GetClientAsync(factory, KeyId, CancellationToken.None);
        var second = await GetClientAsync(factory, KeyId, CancellationToken.None);

        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task ExecuteAsync_NullOperation_Throws()
    {
        var factory = CreateFactory();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory
                .ExecuteAsync<CryptographyClient>(KeyVersionId, null!, CancellationToken.None)
                .AsTask()
        );
    }

    #endregion

    #region ExecuteKeyClientAsync Tests

    private static async ValueTask<KeyClient> GetKeyClientAsync(
        DefaultAzureKeyVaultClientFactory factory,
        Uri vaultUri,
        CancellationToken cancellationToken
    ) =>
        await factory.ExecuteKeyClientAsync(
            vaultUri,
            (client, _) => ValueTask.FromResult(client),
            cancellationToken
        );

    [Fact]
    public async Task ExecuteKeyClientAsync_SameVault_RunsOperationsWithTheSameClient()
    {
        var factory = CreateFactory();

        var first = await GetKeyClientAsync(factory, VaultUri, CancellationToken.None);
        var second = await GetKeyClientAsync(factory, VaultUri, CancellationToken.None);

        Assert.Same(first, second);
        Assert.Equal(VaultUri, first.VaultUri);
    }

    [Fact]
    public async Task ExecuteKeyClientAsync_DifferentVaults_RunsOperationsWithDifferentClients()
    {
        var factory = CreateFactory();

        var first = await GetKeyClientAsync(factory, VaultUri, CancellationToken.None);
        var second = await GetKeyClientAsync(factory, OtherVaultUri, CancellationToken.None);

        Assert.NotSame(first, second);
        Assert.Equal(OtherVaultUri, second.VaultUri);
    }

    [Fact]
    public async Task ExecuteKeyClientAsync_Operation_ReturnsItsResult()
    {
        var factory = CreateFactory();

        var result = await factory.ExecuteKeyClientAsync(
            VaultUri,
            (_, _) => ValueTask.FromResult(42),
            CancellationToken.None
        );

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task ExecuteKeyClientAsync_NullVaultUri_Throws()
    {
        var factory = CreateFactory();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory
                .ExecuteKeyClientAsync(
                    null!,
                    (_, _) => ValueTask.FromResult(0),
                    CancellationToken.None
                )
                .AsTask()
        );
    }

    [Fact]
    public async Task ExecuteKeyClientAsync_NullOperation_Throws()
    {
        var factory = CreateFactory();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory.ExecuteKeyClientAsync<int>(VaultUri, null!, CancellationToken.None).AsTask()
        );
    }

    #endregion

    #region ExecuteKeyClientWithoutRetryAsync Tests

    private static async ValueTask<KeyClient> GetKeyClientWithoutRetryAsync(
        DefaultAzureKeyVaultClientFactory factory,
        Uri vaultUri,
        CancellationToken cancellationToken
    ) =>
        await factory.ExecuteKeyClientWithoutRetryAsync(
            vaultUri,
            (client, _) => ValueTask.FromResult(client),
            cancellationToken
        );

    [Fact]
    public async Task ExecuteKeyClientWithoutRetryAsync_SameVault_RunsOperationsWithTheSameClient()
    {
        var factory = CreateFactory();

        var first = await GetKeyClientWithoutRetryAsync(factory, VaultUri, CancellationToken.None);
        var second = await GetKeyClientWithoutRetryAsync(factory, VaultUri, CancellationToken.None);

        Assert.Same(first, second);
        Assert.Equal(VaultUri, first.VaultUri);
    }

    [Fact]
    public async Task ExecuteKeyClientWithoutRetryAsync_DifferentVaults_RunsOperationsWithDifferentClients()
    {
        var factory = CreateFactory();

        var first = await GetKeyClientWithoutRetryAsync(factory, VaultUri, CancellationToken.None);
        var second = await GetKeyClientWithoutRetryAsync(
            factory,
            OtherVaultUri,
            CancellationToken.None
        );

        Assert.NotSame(first, second);
        Assert.Equal(OtherVaultUri, second.VaultUri);
    }

    [Fact]
    public async Task ExecuteKeyClientWithoutRetryAsync_SameVault_RunsOperationsWithAnotherClientThanTheRetryingOne()
    {
        var factory = CreateFactory();

        var withRetry = await GetKeyClientAsync(factory, VaultUri, CancellationToken.None);
        var withoutRetry = await GetKeyClientWithoutRetryAsync(
            factory,
            VaultUri,
            CancellationToken.None
        );

        Assert.NotSame(withRetry, withoutRetry);
    }

    [Fact]
    public async Task ExecuteKeyClientWithoutRetryAsync_Operation_ReturnsItsResult()
    {
        var factory = CreateFactory();

        var result = await factory.ExecuteKeyClientWithoutRetryAsync(
            VaultUri,
            (_, _) => ValueTask.FromResult(42),
            CancellationToken.None
        );

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task ExecuteKeyClientWithoutRetryAsync_NullVaultUri_Throws()
    {
        var factory = CreateFactory();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory
                .ExecuteKeyClientWithoutRetryAsync(
                    null!,
                    (_, _) => ValueTask.FromResult(0),
                    CancellationToken.None
                )
                .AsTask()
        );
    }

    [Fact]
    public async Task ExecuteKeyClientWithoutRetryAsync_NullOperation_Throws()
    {
        var factory = CreateFactory();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory
                .ExecuteKeyClientWithoutRetryAsync<int>(VaultUri, null!, CancellationToken.None)
                .AsTask()
        );
    }

    #endregion
}
