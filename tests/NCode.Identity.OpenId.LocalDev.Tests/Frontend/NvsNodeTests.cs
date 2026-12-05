// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using NCode.Identity.OpenId.LocalDev.Frontend;

namespace NCode.Identity.OpenId.LocalDev.Tests.Frontend;

public class NvsNodeTests : IDisposable
{
    private string Root { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private string CreateInstall(string version, bool withX64 = true)
    {
        var versionDirectory = Path.Combine(Root, version);
        Directory.CreateDirectory(versionDirectory);

        var x64Directory = Path.Combine(versionDirectory, "x64");
        if (withX64)
        {
            Directory.CreateDirectory(x64Directory);
        }

        return x64Directory;
    }

    #region FindDirectory Tests

    [Fact]
    public void FindDirectory_WhenMultipleVersions_PicksNumericallyNewest()
    {
        CreateInstall("22.9.0");
        var expected = CreateInstall("22.22.2");

        var result = NvsNode.FindDirectory(Root, 22, "x64");

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenOtherMajorIsNewer_IgnoresOtherMajor()
    {
        var expected = CreateInstall("22.9.0");
        CreateInstall("24.1.0");

        var result = NvsNode.FindDirectory(Root, 22, "x64");

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenDirectoryIsNotAVersion_IgnoresDirectory()
    {
        var expected = CreateInstall("22.9.0");
        CreateInstall("22.foo");

        var result = NvsNode.FindDirectory(Root, 22, "x64");

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenNewestHasNoX64_ReturnsNextNewest()
    {
        var expected = CreateInstall("22.9.0");
        CreateInstall("22.22.2", withX64: false);

        var result = NvsNode.FindDirectory(Root, 22, "x64");

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenNoInstallOfMajor_ReturnsNull()
    {
        CreateInstall("24.1.0");

        var result = NvsNode.FindDirectory(Root, 22, "x64");

        Assert.Null(result);
    }

    [Fact]
    public void FindDirectory_WhenBinarySubdirectoryIsNested_FindsItUnderTheNewestVersion()
    {
        var binarySubdirectory = Path.Combine("arm64", "bin");
        Directory.CreateDirectory(Path.Combine(Root, "22.9.0", binarySubdirectory));
        var expected = Path.Combine(Root, "22.22.2", binarySubdirectory);
        Directory.CreateDirectory(expected);

        var result = NvsNode.FindDirectory(Root, 22, binarySubdirectory);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenOnlyAnotherArchitectureIsInstalled_ReturnsNull()
    {
        CreateInstall("22.22.2");

        var result = NvsNode.FindDirectory(Root, 22, Path.Combine("arm64", "bin"));

        Assert.Null(result);
    }

    [Fact]
    public void FindDirectory_WhenRootDoesNotExist_ReturnsNull()
    {
        var result = NvsNode.FindDirectory(Root, 22, "x64");

        Assert.Null(result);
    }

    #endregion

    #region GetArchitectureName Tests

    [Theory]
    [InlineData(Architecture.X64, "x64")]
    [InlineData(Architecture.Arm64, "arm64")]
    [InlineData(Architecture.X86, "x86")]
    [InlineData(Architecture.Arm, null)]
    [InlineData(Architecture.S390x, null)]
    public void GetArchitectureName_WhenGivenAnArchitecture_ReturnsNvsFolderName(
        Architecture architecture,
        string? expected
    )
    {
        var result = NvsNode.GetArchitectureName(architecture);

        Assert.Equal(expected, result);
    }

    #endregion

    #region GetWindowsHome Tests

    [Fact]
    public void GetWindowsHome_WhenNvsHomeIsSet_ReturnsNvsHome()
    {
        var nvsHome = Path.Combine(Root, "custom");
        var localApplicationData = Path.Combine(Root, "local");

        var result = NvsNode.GetWindowsHome(nvsHome, localApplicationData);

        Assert.Equal(nvsHome, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void GetWindowsHome_WhenNvsHomeIsNotSet_ReturnsNvsUnderLocalApplicationData(
        string? nvsHome
    )
    {
        var localApplicationData = Path.Combine(Root, "local");
        var expected = Path.Combine(localApplicationData, "nvs");

        var result = NvsNode.GetWindowsHome(nvsHome, localApplicationData);

        Assert.Equal(expected, result);
    }

    #endregion

    #region GetPosixHome Tests

    [Fact]
    public void GetPosixHome_WhenNvsHomeIsSet_ReturnsNvsHome()
    {
        var nvsHome = Path.Combine(Root, "custom");
        var userProfile = Path.Combine(Root, "home");

        var result = NvsNode.GetPosixHome(nvsHome, userProfile);

        Assert.Equal(nvsHome, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void GetPosixHome_WhenNvsHomeIsNotSet_ReturnsDotNvsUnderUserProfile(string? nvsHome)
    {
        var userProfile = Path.Combine(Root, "home");
        var expected = Path.Combine(userProfile, ".nvs");

        var result = NvsNode.GetPosixHome(nvsHome, userProfile);

        Assert.Equal(expected, result);
    }

    #endregion

    #region GetWindowsBinarySubdirectory Tests

    [Theory]
    [InlineData(Architecture.X64, "x64")]
    [InlineData(Architecture.Arm64, "arm64")]
    [InlineData(Architecture.Arm, null)]
    public void GetWindowsBinarySubdirectory_WhenGivenAnArchitecture_ReturnsArchitectureFolder(
        Architecture architecture,
        string? expected
    )
    {
        var result = NvsNode.GetWindowsBinarySubdirectory(architecture);

        Assert.Equal(expected, result);
    }

    #endregion

    #region GetPosixBinarySubdirectory Tests

    [Fact]
    public void GetPosixBinarySubdirectory_WhenArm64_ReturnsArm64Bin()
    {
        var expected = Path.Combine("arm64", "bin");

        var result = NvsNode.GetPosixBinarySubdirectory(Architecture.Arm64);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetPosixBinarySubdirectory_WhenX64_ReturnsX64Bin()
    {
        var expected = Path.Combine("x64", "bin");

        var result = NvsNode.GetPosixBinarySubdirectory(Architecture.X64);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetPosixBinarySubdirectory_WhenArchitectureHasNoFolder_ReturnsNull()
    {
        var result = NvsNode.GetPosixBinarySubdirectory(Architecture.Arm);

        Assert.Null(result);
    }

    #endregion
}
