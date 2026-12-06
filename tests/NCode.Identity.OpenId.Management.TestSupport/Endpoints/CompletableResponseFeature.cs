// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Http.Features;

namespace NCode.Identity.OpenId.Management.Endpoints;

/// <summary>
/// Provides an <see cref="IHttpResponseFeature"/> that records the callbacks registered to run once the response is
/// written, and runs them when a test completes the response.
/// </summary>
public sealed class CompletableResponseFeature : HttpResponseFeature
{
    private List<(Func<object, Task> Callback, object State)> Callbacks { get; } = [];

    /// <inheritdoc />
    public override void OnCompleted(Func<object, Task> callback, object state) =>
        Callbacks.Add((callback, state));

    /// <summary>
    /// Runs every recorded callback in order, as the server does once the response is written.
    /// </summary>
    /// <param name="cancellationToken">The <see cref="CancellationToken"/> that stops the callbacks.</param>
    public async ValueTask CompleteAsync(CancellationToken cancellationToken)
    {
        foreach (var (callback, state) in Callbacks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await callback(state);
        }
    }
}
