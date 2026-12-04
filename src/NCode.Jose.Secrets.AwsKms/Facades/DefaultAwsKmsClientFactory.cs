// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Amazon.KeyManagementService;
using JetBrains.Annotations;

namespace NCode.Identity.Secrets.AwsKms.Facades;

/// <summary>
/// Provides the default implementation of <see cref="IAwsKmsClientFactory"/>: one
/// <see cref="AmazonKeyManagementServiceClient"/> for each region, created on first use and shared by every caller.
/// </summary>
/// <remarks>
/// <para>
/// A client resolves its credentials through the default chain of the AWS SDK (a web identity token, a
/// shared profile, container credentials or instance credentials) on its first request, so creating a client never
/// fails for lack of credentials; the first call that uses one does.
/// </para>
/// <para>
/// Entries for a region are created with <see cref="LazyThreadSafetyMode.PublicationOnly"/>, so a failure to create a
/// client is not cached. Callers that race to create the same entry can each build a client, and only the client that is
/// stored is kept: the others are never stored, so <see cref="Dispose"/> cannot dispose them.
/// </para>
/// </remarks>
// See ADR-1235 and ADR-1414.
[ExcludeFromCodeCoverage(
    Justification = "Creates AWS SDK clients; a passthrough to AWSSDK.KeyManagementService."
)]
[PublicAPI]
public sealed class DefaultAwsKmsClientFactory : IAwsKmsClientFactory, IDisposable
{
    private ConcurrentDictionary<
        string,
        Lazy<AmazonKeyManagementServiceClient>
    > RegionClients { get; } = new(StringComparer.Ordinal);

    private ConcurrentDictionary<
        string,
        Lazy<AmazonKeyManagementServiceClient>
    > NoRetryRegionClients { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteAsync<TResult>(
        string region,
        Func<IAmazonKeyManagementService, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);

        var regionClient = GetRegionClient(region);
        return operation(regionClient, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteWithoutRetryAsync<TResult>(
        string region,
        Func<IAmazonKeyManagementService, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);

        var noRetryRegionClient = GetNoRetryRegionClient(region);
        return operation(noRetryRegionClient, cancellationToken);
    }

    private AmazonKeyManagementServiceClient GetRegionClient(string region) =>
        RegionClients
            .GetOrAdd(
                region,
                static name => new Lazy<AmazonKeyManagementServiceClient>(
                    () =>
                    {
                        var config = AwsKmsClientConfiguration.Create(name);
                        return new AmazonKeyManagementServiceClient(config);
                    },
                    LazyThreadSafetyMode.PublicationOnly
                )
            )
            .Value;

    private AmazonKeyManagementServiceClient GetNoRetryRegionClient(string region) =>
        NoRetryRegionClients
            .GetOrAdd(
                region,
                static name => new Lazy<AmazonKeyManagementServiceClient>(
                    () =>
                    {
                        var config = AwsKmsClientConfiguration.CreateWithoutRetry(name);
                        return new AmazonKeyManagementServiceClient(config);
                    },
                    LazyThreadSafetyMode.PublicationOnly
                )
            )
            .Value;

    /// <summary>
    /// Disposes every client that has been created.
    /// </summary>
    public void Dispose()
    {
        foreach (var lazy in RegionClients.Values.Concat(NoRetryRegionClients.Values))
        {
            if (lazy.IsValueCreated)
            {
                lazy.Value.Dispose();
            }
        }
    }
}
