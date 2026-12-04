// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Microsoft.AspNetCore.Http;
using NCode.Identity.OpenId.GlobalDirectory;

namespace NCode.Identity.OpenId.Management.Endpoints;

public class DirectoryUnavailableProblemTests
{
    #region Create Tests

    [Fact]
    public void Create_Always_Answers503WithTheDetailAndRetryAfter()
    {
        var httpContext = new DefaultHttpContext();

        var problem = DirectoryUnavailableProblem.Create(httpContext);

        var statusCode = problem.StatusCode;
        var detail = problem.ProblemDetails.Detail;
        var retryAfter = httpContext.Response.Headers.RetryAfter.ToString();
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, statusCode);
        Assert.Equal("The global directory is unavailable. Retry the request.", detail);
        Assert.Equal($"{GlobalDirectoryProtocol.UnavailableRetryAfterSeconds}", retryAfter);
    }

    #endregion
}
