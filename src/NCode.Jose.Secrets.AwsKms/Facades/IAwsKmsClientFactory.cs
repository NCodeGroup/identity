// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Amazon.KeyManagementService;
using JetBrains.Annotations;

namespace NCode.Identity.Secrets.AwsKms.Facades;

/// <summary>
/// Runs calls with the AWS Key Management Service client for a region, so the code that wraps and unwraps keys can be
/// tested without calling AWS.
/// </summary>
// See ADR-1235.
[PublicAPI]
public interface IAwsKmsClientFactory
{
    /// <summary>
    /// Runs an operation with the client for the specified region, with the credentials of the deployment. The same
    /// client serves every call with the same region.
    /// </summary>
    /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
    /// <param name="region">The system name of the AWS region, such as <c>us-west-2</c>.</param>
    /// <param name="operation">
    /// The operation to run with the <see cref="IAmazonKeyManagementService"/> that calls the KMS endpoint of the
    /// region.
    /// </param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result of the operation.</returns>
    ValueTask<TResult> ExecuteAsync<TResult>(
        string region,
        Func<IAmazonKeyManagementService, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Runs an operation with a client for the specified region that never retries a failed call, with the credentials
    /// of the deployment. The same client serves every call with the same region.
    /// </summary>
    /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
    /// <param name="region">The system name of the AWS region, such as <c>us-west-2</c>.</param>
    /// <param name="operation">
    /// The operation to run with the <see cref="IAmazonKeyManagementService"/> that calls the KMS endpoint of the
    /// region.
    /// </param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result of the operation.</returns>
    ValueTask<TResult> ExecuteWithoutRetryAsync<TResult>(
        string region,
        Func<IAmazonKeyManagementService, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    );
}
