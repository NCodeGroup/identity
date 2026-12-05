// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Azure.Identity;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using JetBrains.Annotations;

namespace NCode.Identity.Secrets.AzureKeyVault.Facades;

/// <summary>
/// Provides the default implementation of <see cref="IAzureKeyVaultClientFactory"/>: one
/// <see cref="CryptographyClient"/> for each key version identifier, created on first use and shared by every caller, a
/// new <see cref="CryptographyClient"/> for each call with a versionless key identifier, one
/// <see cref="DefaultAzureCredential"/> shared by every client of the deployment's own identity, one
/// <see cref="KeyClient"/> for each vault and one more <see cref="KeyClient"/> for each vault that never retries. Every
/// call runs with the deployment's own identity.
/// </summary>
/// <remarks>
/// A client downloads its key on first use and then wraps locally with that key version for its whole lifetime, so a
/// versionless identifier gets a new client for each call, and a wrap therefore always uses the key's current version.
/// <see cref="DefaultAzureCredential"/> honors the <c>AZURE_TOKEN_CREDENTIALS</c> environment variable (the chart sets
/// it to <c>WorkloadIdentityCredential</c>, so exactly one credential is tried).
/// </remarks>
// See ADR-1260 and ADR-1542.
[PublicAPI]
public sealed class DefaultAzureKeyVaultClientFactory : IAzureKeyVaultClientFactory
{
    private Lazy<AzureDirectoryClients> OwnClients { get; } =
        new(() => AzureDirectoryClients.Create(directory: null));

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteAsync<TResult>(
        string keyId,
        Func<CryptographyClient, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);

        var ownClient = OwnClients.Value.GetClient(keyId);
        return operation(ownClient, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteKeyClientAsync<TResult>(
        Uri vaultUri,
        Func<KeyClient, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(vaultUri);
        ArgumentNullException.ThrowIfNull(operation);

        var keyClient = OwnClients.Value.GetKeyClient(vaultUri);
        return operation(keyClient, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteKeyClientWithoutRetryAsync<TResult>(
        Uri vaultUri,
        Func<KeyClient, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(vaultUri);
        ArgumentNullException.ThrowIfNull(operation);

        var keyClient = OwnClients.Value.GetKeyClientWithoutRetry(vaultUri);
        return operation(keyClient, cancellationToken);
    }
}
