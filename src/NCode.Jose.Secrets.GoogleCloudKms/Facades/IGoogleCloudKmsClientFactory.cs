// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Google.Cloud.Kms.V1;
using JetBrains.Annotations;

namespace NCode.Identity.Secrets.GoogleCloudKms.Facades;

/// <summary>
/// Runs calls with the Google Cloud Key Management Service client, so the code that holds, signs with and decrypts with
/// keys can be tested without calling Google Cloud.
/// </summary>
// See ADR-1542.
[PublicAPI]
public interface IGoogleCloudKmsClientFactory
{
    /// <summary>
    /// Runs an operation with the client of the deployment, which uses the deployment's own credentials. The same
    /// client serves every call.
    /// </summary>
    /// <typeparam name="TResult">The type of the result of the operation.</typeparam>
    /// <param name="operation">
    /// The operation to run with the <see cref="KeyManagementServiceClient"/> that calls the Cloud KMS endpoint.
    /// </param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result of the operation.</returns>
    ValueTask<TResult> ExecuteAsync<TResult>(
        Func<KeyManagementServiceClient, CancellationToken, ValueTask<TResult>> operation,
        CancellationToken cancellationToken
    );
}
