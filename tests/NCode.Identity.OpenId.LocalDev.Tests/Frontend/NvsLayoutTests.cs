// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using NCode.Identity.OpenId.LocalDev.Frontend;

namespace NCode.Identity.OpenId.LocalDev.Tests.Frontend;

public class NvsLayoutTests
{
    private static string Root { get; } =
        Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    #region ForWindows Tests

    [Fact]
    public void ForWindows_WhenNvsHomeIsSet_UsesNvsHome()
    {
        var nvsHome = Path.Combine(Root, "custom");
        var localApplicationData = Path.Combine(Root, "local");

        var result = NvsLayout.ForWindows(nvsHome, localApplicationData, Architecture.X64);

        Assert.Equal(nvsHome, result.Home);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ForWindows_WhenNvsHomeIsNotSet_UsesNvsUnderLocalApplicationData(string? nvsHome)
    {
        var localApplicationData = Path.Combine(Root, "local");
        var expected = Path.Combine(localApplicationData, "nvs");

        var result = NvsLayout.ForWindows(nvsHome, localApplicationData, Architecture.X64);

        Assert.Equal(expected, result.Home);
    }

    [Theory]
    [InlineData(Architecture.X64, "x64")]
    [InlineData(Architecture.Arm64, "arm64")]
    [InlineData(Architecture.Arm, null)]
    public void ForWindows_WhenGivenAnArchitecture_UsesArchitectureFolder(
        Architecture architecture,
        string? expected
    )
    {
        var localApplicationData = Path.Combine(Root, "local");

        var result = NvsLayout.ForWindows(null, localApplicationData, architecture);

        Assert.Equal(expected, result.BinarySubdirectory);
    }

    #endregion

    #region ForPosix Tests

    [Fact]
    public void ForPosix_WhenNvsHomeIsSet_UsesNvsHome()
    {
        var nvsHome = Path.Combine(Root, "custom");
        var userProfile = Path.Combine(Root, "home");

        var result = NvsLayout.ForPosix(nvsHome, userProfile, Architecture.X64);

        Assert.Equal(nvsHome, result.Home);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ForPosix_WhenNvsHomeIsNotSet_UsesDotNvsUnderUserProfile(string? nvsHome)
    {
        var userProfile = Path.Combine(Root, "home");
        var expected = Path.Combine(userProfile, ".nvs");

        var result = NvsLayout.ForPosix(nvsHome, userProfile, Architecture.X64);

        Assert.Equal(expected, result.Home);
    }

    [Theory]
    [InlineData(Architecture.X64, "x64")]
    [InlineData(Architecture.Arm64, "arm64")]
    public void ForPosix_WhenGivenAnArchitecture_UsesArchitectureBinFolder(
        Architecture architecture,
        string name
    )
    {
        var userProfile = Path.Combine(Root, "home");
        var expected = Path.Combine(name, "bin");

        var result = NvsLayout.ForPosix(null, userProfile, architecture);

        Assert.Equal(expected, result.BinarySubdirectory);
    }

    [Fact]
    public void ForPosix_WhenArchitectureHasNoFolder_HasNoBinarySubdirectory()
    {
        var userProfile = Path.Combine(Root, "home");

        var result = NvsLayout.ForPosix(null, userProfile, Architecture.Arm);

        Assert.Null(result.BinarySubdirectory);
    }

    #endregion
}
