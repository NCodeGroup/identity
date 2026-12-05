// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Azure.Security.KeyVault.Keys.Cryptography;
using Moq;
using NCode.Identity.Secrets.AzureKeyVault.Facades;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Jose.Secrets.AzureKeyVault.Facades;
using Xunit;

namespace NCode.Identity.Secrets.AzureKeyVault.Tests.Facades;

public class DefaultAzureKeyVaultKeyAccessClientFactoryTests : BaseTests
{
    private const string KeyId = "https://contoso.vault.azure.net/keys/ncode-identity-root";

    private const string KeyVersionId = KeyId + "/0123456789abcdef0123456789abcdef";

    private const string DirectoryId = "11111111-2222-3333-4444-555555555555";

    private const string OtherDirectoryId = "66666666-7777-8888-9999-aaaaaaaaaaaa";

    private static DefaultAzureKeyVaultKeyAccessClientFactory CreateFactory() =>
        new(new DefaultAzureKeyVaultClientFactory(), TimeProvider.System);

    // The client that the operation receives, which the factory hands out for the key and access.
    private static async ValueTask<CryptographyClient> GetClientAsync(
        DefaultAzureKeyVaultKeyAccessClientFactory factory,
        string keyId,
        KeyAccess? access,
        CancellationToken cancellationToken
    ) =>
        await factory.ExecuteAsync(
            keyId,
            access,
            (client, _) => ValueTask.FromResult(client),
            cancellationToken
        );

    #region ExecuteAsync Tests

    [Fact]
    public async Task ExecuteAsync_SameDirectoryAndKeyVersionId_RunsOperationsWithTheSameClient()
    {
        using var factory = CreateFactory();

        var first = await GetClientAsync(
            factory,
            KeyVersionId,
            new KeyAccess(DirectoryId, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            KeyVersionId,
            new KeyAccess(DirectoryId, "tenant:other"),
            CancellationToken.None
        );

        Assert.Same(first, second);
    }

    [Fact]
    public async Task ExecuteAsync_KeyVersionIdUnderDifferentDirectories_RunsOperationsWithDifferentClients()
    {
        using var factory = CreateFactory();

        var first = await GetClientAsync(
            factory,
            KeyVersionId,
            new KeyAccess(DirectoryId, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            KeyVersionId,
            new KeyAccess(OtherDirectoryId, "tenant:acme"),
            CancellationToken.None
        );
        var own = await GetClientAsync(factory, KeyVersionId, access: null, CancellationToken.None);

        Assert.NotSame(first, second);
        Assert.NotSame(first, own);
        Assert.NotSame(second, own);
    }

    [Fact]
    public async Task ExecuteAsync_DirectoryWithVersionlessKeyId_RunsOperationsWithNewClients()
    {
        using var factory = CreateFactory();

        var first = await GetClientAsync(
            factory,
            KeyId,
            new KeyAccess(DirectoryId, "tenant:acme"),
            CancellationToken.None
        );
        var second = await GetClientAsync(
            factory,
            KeyId,
            new KeyAccess(DirectoryId, "tenant:acme"),
            CancellationToken.None
        );

        Assert.NotSame(first, second);
    }

    [Fact]
    public async Task ExecuteAsync_OperationFailsForAnotherDirectory_KeepsTheClientOfTheDirectory()
    {
        using var factory = CreateFactory();
        var access = new KeyAccess(DirectoryId, "tenant:acme");
        var failure = new InvalidOperationException("The directory has not consented.");
        var before = await GetClientAsync(factory, KeyVersionId, access, CancellationToken.None);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            factory
                .ExecuteAsync<CryptographyClient>(
                    KeyVersionId,
                    new KeyAccess(OtherDirectoryId, "tenant:acme"),
                    (_, _) => throw failure,
                    CancellationToken.None
                )
                .AsTask()
        );
        var after = await GetClientAsync(factory, KeyVersionId, access, CancellationToken.None);

        Assert.Same(failure, exception);
        Assert.Same(before, after);
    }

    [Fact]
    public async Task ExecuteAsync_NullOperation_Throws()
    {
        using var factory = CreateFactory();

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            factory
                .ExecuteAsync<CryptographyClient>(
                    KeyVersionId,
                    access: null,
                    null!,
                    CancellationToken.None
                )
                .AsTask()
        );
    }

    [Fact]
    public async Task ExecuteAsync_NullAccess_RunsTheOperationWithTheProvidersClient()
    {
        var clientFactory = CreateStrictMock<IAzureKeyVaultClientFactory>();
        clientFactory
            .Setup(x =>
                x.ExecuteAsync(
                    KeyVersionId,
                    It.IsAny<Func<CryptographyClient, CancellationToken, ValueTask<int>>>(),
                    CancellationToken.None
                )
            )
            .ReturnsAsync(42)
            .Verifiable();
        using var factory = new DefaultAzureKeyVaultKeyAccessClientFactory(
            clientFactory.Object,
            TimeProvider.System
        );

        var result = await factory.ExecuteAsync(
            KeyVersionId,
            access: null,
            (_, _) => ValueTask.FromResult(42),
            CancellationToken.None
        );

        Assert.Equal(42, result);
    }

    #endregion
}
