// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using Amazon.KeyManagementService;
using NCode.Identity.Secrets.KeyWrapping;

namespace NCode.Identity.Secrets.AwsKms.Facades;

/// <summary>
/// Provides the default implementation of <see cref="IAwsKmsKeyAccessClientFactory"/>: a call without access uses the
/// client of <see cref="IAwsKmsClientFactory"/>, and a call with access uses one client for each region and access, held
/// by a <see cref="KeyAccessClientCache{TClient}"/>.
/// </summary>
/// <remarks>
/// A role that the holder of the key grants through an identity gets its own <see cref="AssumedRoleKmsClient"/>, whose
/// credentials come from STS AssumeRole with the binding as the external ID. The cache keeps a client for an identity
/// once a call through it succeeds.
/// </remarks>
// See ADR-1414 and ADR-1542.
[ExcludeFromCodeCoverage(
    Justification = "Creates AWS SDK clients; a passthrough to AWSSDK.KeyManagementService."
)]
internal sealed class DefaultAwsKmsKeyAccessClientFactory(
    IAwsKmsClientFactory clientFactory,
    TimeProvider timeProvider
) : IAwsKmsKeyAccessClientFactory, IDisposable
{
    private static TimeSpan AssumedRoleIdleTimeout { get; } = TimeSpan.FromDays(1);

    private KeyAccessClientCache<AssumedRoleKmsClient> AssumedRoleClients { get; } =
        new(timeProvider, AssumedRoleIdleTimeout);

    /// <inheritdoc />
    public ValueTask<TResult> ExecuteAsync<TResult>(
        string region,
        KeyAccess? access,
        Func<IAmazonKeyManagementService, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (access is null)
        {
            return clientFactory.ExecuteAsync(region, operation, cancellationToken);
        }

        return AssumedRoleClients.UseAsync(
            $"{region}|{access.Identity}|{access.Binding}",
            _ =>
            {
                var assumedRole = AssumedRoleKmsClient.Create(region, access);
                return ValueTask.FromResult(assumedRole);
            },
            (assumedRole, token) => operation(assumedRole.Client, token),
            cancellationToken
        );
    }

    /// <summary>
    /// Disposes every client of an assumed role, with its credentials.
    /// </summary>
    public void Dispose() => AssumedRoleClients.Dispose();
}
