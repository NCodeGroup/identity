// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Azure.Security.KeyVault.Keys.Cryptography;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Jose.Secrets.AzureKeyVault.Facades;

namespace NCode.Identity.Secrets.AzureKeyVault.Facades;

/// <summary>
/// Provides the default implementation of <see cref="IAzureKeyVaultKeyAccessClientFactory"/>: a call without access
/// uses the client of <see cref="IAzureKeyVaultClientFactory"/>, and a call with access uses one
/// <see cref="AzureDirectoryClients"/> for each Microsoft Entra directory that the access names, held by a
/// <see cref="KeyAccessClientCache{TClient}"/>.
/// </summary>
/// <remarks>
/// A directory gets its own credential, which requests tokens for that directory, so the deployment's multi-tenant
/// application reaches a key in a directory that consented to it. The cache keeps the credential and clients of a
/// directory once a call through it succeeds.
/// </remarks>
// See ADR-1414 and ADR-1542.
internal sealed class DefaultAzureKeyVaultKeyAccessClientFactory(
    IAzureKeyVaultClientFactory clientFactory,
    TimeProvider timeProvider
) : IAzureKeyVaultKeyAccessClientFactory, IDisposable
{
    private static TimeSpan DirectoryIdleTimeout { get; } = TimeSpan.FromDays(1);

    private KeyAccessClientCache<AzureDirectoryClients> DirectoryClients { get; } =
        new(timeProvider, DirectoryIdleTimeout);

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteAsync<TResult>(
        string keyId,
        KeyAccess? access,
        Func<CryptographyClient, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (access is null)
        {
            return clientFactory.ExecuteAsync(keyId, operation, cancellationToken);
        }

        return DirectoryClients.UseAsync(
            access.Identity,
            _ =>
            {
                var directoryClients = AzureDirectoryClients.Create(access.Identity);
                return ValueTask.FromResult(directoryClients);
            },
            (clients, token) =>
            {
                var client = clients.GetClient(keyId);
                return operation(client, token);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Disposes the cache of the clients of the directories.
    /// </summary>
    public void Dispose() => DirectoryClients.Dispose();
}
