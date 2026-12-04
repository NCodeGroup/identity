// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NCode.Identity.AspNetCore;
using NCode.Identity.OpenId.GlobalDirectory;

namespace NCode.Identity.OpenId.Management.Endpoints;

/// <summary>
/// The answer of the management <c>/api</c> surface to a request whose route needs the global directory while it cannot
/// be reached: <c>503 Service Unavailable</c> with a <c>Retry-After</c>.
/// </summary>
internal static class DirectoryUnavailableProblem
{
    /// <summary>
    /// Creates the <c>503 Service Unavailable</c> answer for a request that needs the directory while it cannot be
    /// reached, and sets its <c>Retry-After</c> header on the response.
    /// </summary>
    /// <param name="httpContext">The <see cref="HttpContext"/> for the current request.</param>
    /// <returns>The <see cref="ProblemHttpResult"/> that asks the caller to retry.</returns>
    public static ProblemHttpResult Create(HttpContext httpContext)
    {
        var retryAfter = TimeSpan.FromSeconds(GlobalDirectoryProtocol.UnavailableRetryAfterSeconds);
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Detail = "The global directory is unavailable. Retry the request.",
        };

        return RetryAfterProblem.Create(httpContext, retryAfter, problem);
    }
}
