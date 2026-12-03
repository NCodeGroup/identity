// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.OpenId.Persistence;

namespace NCode.Identity.OpenId.Management.Endpoints;

public sealed class DirectoryPageCursorTests
{
    private const string Collection = "directory/cells/cell-a/tenants";

    #region Protect Tests

    [Fact]
    public void Protect_Always_RoundTripsTheContinuation()
    {
        var protector = TestPageCursorProtector.Instance;

        var cursor = DirectoryPageCursor.Protect(protector, Collection, "tenant-a");
        var continuation = DirectoryPageCursor.UnprotectOrDefault(protector, Collection, cursor);

        Assert.Equal("tenant-a", continuation);
    }

    #endregion

    #region UnprotectOrDefault Tests

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void UnprotectOrDefault_WhenTheCursorIsNullOrEmpty_ReturnsNull(string? cursor)
    {
        var protector = TestPageCursorProtector.Instance;

        var continuation = DirectoryPageCursor.UnprotectOrDefault(protector, Collection, cursor);

        Assert.Null(continuation);
    }

    [Fact]
    public void UnprotectOrDefault_WhenTheCursorWasIssuedForAnotherCollection_ReturnsNull()
    {
        var protector = TestPageCursorProtector.Instance;
        var cursor = DirectoryPageCursor.Protect(
            protector,
            "directory/cells/cell-b/tenants",
            "tenant-a"
        );

        var continuation = DirectoryPageCursor.UnprotectOrDefault(protector, Collection, cursor);

        Assert.Null(continuation);
    }

    [Fact]
    public void UnprotectOrDefault_WhenTheCursorHoldsNoBytes_ReturnsNull()
    {
        var protector = TestPageCursorProtector.Instance;
        var cursor = protector.Protect(Collection, []);

        var continuation = DirectoryPageCursor.UnprotectOrDefault(protector, Collection, cursor);

        Assert.Null(continuation);
    }

    [Fact]
    public void UnprotectOrDefault_WhenTheCursorIsNotUtf8_ReturnsNull()
    {
        var protector = TestPageCursorProtector.Instance;
        var cursor = protector.Protect(Collection, [0xFF, 0xFE]);

        var continuation = DirectoryPageCursor.UnprotectOrDefault(protector, Collection, cursor);

        Assert.Null(continuation);
    }

    [Fact]
    public void UnprotectOrDefault_WhenTheContinuationIsLongerThanTheBuffer_ReturnsNull()
    {
        var protector = TestPageCursorProtector.Instance;
        var bytes = new byte[1025];
        Array.Fill(bytes, (byte)'a');
        var cursor = protector.Protect(Collection, bytes);

        var continuation = DirectoryPageCursor.UnprotectOrDefault(protector, Collection, cursor);

        Assert.Null(continuation);
    }

    #endregion
}
