// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using NCode.Jwt.SdJwt.Digests;
using NCode.Jwt.SdJwt.Processing;
using NCode.Jwt.SdJwt.Verification;

namespace NCode.Jwt.SdJwt.Tests.Processing;

public class SdJwtPayloadProcessorTests
{
    #region Process Tests

    [Theory]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("null")]
    public void Process_WhenPayloadIsNotAnObject_Throws(string payloadJson)
    {
        var processor = new SdJwtPayloadProcessor(
            SdJwtDigestAlgorithms.Sha256,
            maxNestingDepth: 32,
            profile: null
        );

        var exception = Assert.Throws<SdJwtException>(() =>
            processor.Process(JsonElement.Parse(payloadJson), [])
        );

        Assert.Equal(SdJwtVerificationFailureCodes.InvalidSdJwt, exception.FailureCode);
    }

    #endregion
}
