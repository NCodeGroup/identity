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
        var versionDirectory = Path.Combine(Root, "node", version);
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
        var layout = new NvsLayout(Root, "x64");

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenOtherMajorIsNewer_IgnoresOtherMajor()
    {
        var expected = CreateInstall("22.9.0");
        CreateInstall("24.1.0");
        var layout = new NvsLayout(Root, "x64");

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenDirectoryIsNotAVersion_IgnoresDirectory()
    {
        var expected = CreateInstall("22.9.0");
        CreateInstall("22.foo");
        var layout = new NvsLayout(Root, "x64");

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenNewestHasNoX64_ReturnsNextNewest()
    {
        var expected = CreateInstall("22.9.0");
        CreateInstall("22.22.2", withX64: false);
        var layout = new NvsLayout(Root, "x64");

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenNoInstallOfMajor_ReturnsNull()
    {
        CreateInstall("24.1.0");
        var layout = new NvsLayout(Root, "x64");

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Null(result);
    }

    [Fact]
    public void FindDirectory_WhenBinarySubdirectoryIsNested_FindsItUnderTheNewestVersion()
    {
        var binarySubdirectory = Path.Combine("arm64", "bin");
        Directory.CreateDirectory(Path.Combine(Root, "node", "22.9.0", binarySubdirectory));
        var expected = Path.Combine(Root, "node", "22.22.2", binarySubdirectory);
        Directory.CreateDirectory(expected);
        var layout = new NvsLayout(Root, binarySubdirectory);

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FindDirectory_WhenOnlyAnotherArchitectureIsInstalled_ReturnsNull()
    {
        CreateInstall("22.22.2");
        var layout = new NvsLayout(Root, Path.Combine("arm64", "bin"));

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Null(result);
    }

    [Fact]
    public void FindDirectory_WhenThereIsNoBinarySubdirectory_ReturnsNull()
    {
        CreateInstall("22.22.2");
        var layout = new NvsLayout(Root, null);

        var result = NvsNode.FindDirectory(layout, 22);

        Assert.Null(result);
    }

    [Fact]
    public void FindDirectory_WhenHomeHasNoNodeFolder_ReturnsNull()
    {
        var layout = new NvsLayout(Root, "x64");

        var result = NvsNode.FindDirectory(layout, 22);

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
}
