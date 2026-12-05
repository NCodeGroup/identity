// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Kms.V1;
using NCode.Identity.Secrets.KeyWrapping;
using NCode.Jose.Secrets.GoogleCloudKms.Facades;

namespace NCode.Identity.Secrets.GoogleCloudKms.Facades;

/// <summary>
/// Provides the default implementation of <see cref="IGoogleCloudKmsKeyAccessClientFactory"/>: a call without access
/// uses the client of <see cref="IGoogleCloudKmsClientFactory"/>, and a call with access uses one
/// <see cref="KeyManagementServiceClient"/> for each service account that is impersonated, held by a
/// <see cref="KeyAccessClientCache{TClient}"/>.
/// </summary>
/// <remarks>
/// A service account that the holder of the key grants through an identity gets its own client, whose credential
/// impersonates the service account with the Application Default Credentials as the source, so the service account must
/// grant the source the Service Account Token Creator role. The SDK refreshes the impersonated tokens. A failure to
/// create the client is not cached. The cache keeps a client for a service account once a call through it succeeds.
/// </remarks>
// See ADR-1414 and ADR-1542.
internal class DefaultGoogleCloudKmsKeyAccessClientFactory(
    IGoogleCloudKmsClientFactory clientFactory,
    TimeProvider timeProvider
) : IGoogleCloudKmsKeyAccessClientFactory, IDisposable
{
    private static TimeSpan ImpersonatedIdleTimeout { get; } = TimeSpan.FromDays(1);

    private KeyAccessClientCache<KeyManagementServiceClient> ImpersonatedClients { get; } =
        new(timeProvider, ImpersonatedIdleTimeout);

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteAsync<TResult>(
        KeyAccess? access,
        Func<KeyManagementServiceClient, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (access is null)
        {
            return clientFactory.ExecuteAsync(operation, cancellationToken);
        }

        return ImpersonatedClients.UseAsync(
            access.Identity,
            token => CreateImpersonatedClientAsync(access, token),
            operation,
            cancellationToken
        );
    }

    /// <summary>
    /// Creates the client that impersonates the service account an access names.
    /// </summary>
    /// <param name="access">The access whose identity is the service account to impersonate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The client with the impersonated credential.</returns>
    [ExcludeFromCodeCoverage(
        Justification = "Creates the Google Cloud SDK client and its impersonated credential; a passthrough to Google.Cloud.Kms.V1."
    )]
    internal virtual async ValueTask<KeyManagementServiceClient> CreateImpersonatedClientAsync(
        KeyAccess access,
        CancellationToken cancellationToken
    )
    {
        var source = await GoogleCredential.GetApplicationDefaultAsync(cancellationToken);
        var initializer = new ImpersonatedCredential.Initializer(access.Identity)
        {
            Scopes = KeyManagementServiceClient.DefaultScopes,
        };
        var credential = source.Impersonate(initializer);

        return await new KeyManagementServiceClientBuilder
        {
            GoogleCredential = credential,
        }.BuildAsync(cancellationToken);
    }

    /// <summary>
    /// Releases the cached clients of the impersonated service accounts.
    /// </summary>
    public void Dispose() => ImpersonatedClients.Dispose();
}
