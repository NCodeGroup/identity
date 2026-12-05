// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using Moq;
using NCode.Buffers;
using NCode.Identity.OpenId.LocalDev.Frontend;

namespace NCode.Identity.OpenId.LocalDev.Tests.Frontend;

public class FrontendToolchainGuardTests : IDisposable
{
    private const string LockText = "lockfileVersion: '9.0'\nimporters:\n  .: {}\n";

    private string Root { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private MockRepository Mocks { get; } = new(MockBehavior.Strict);

    public void Dispose()
    {
        Mocks.Verify();

        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private void WriteFile(string relativePath, string text)
    {
        var path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, SecureEncoding.UTF8);
    }

    private void CreateFrontend(
        string modulesText = """{"packageManager":"pnpm@10.34.7"}""",
        string lockText = LockText
    )
    {
        WriteFile(".node-version", "26\n");
        WriteFile(
            Path.Combine("frontend", "package.json"),
            """{"packageManager":"pnpm@10.34.7+sha512.abc"}"""
        );
        WriteFile(Path.Combine("frontend", "node_modules", ".modules.yaml"), modulesText);
        WriteFile(Path.Combine("frontend", "node_modules", ".pnpm", "lock.yaml"), LockText);
        WriteFile(Path.Combine("frontend", "pnpm-lock.yaml"), lockText);
    }

    private Mock<FrontendToolchainGuard> CreateGuard(
        string? nodeVersion,
        string? nvsNodeRoot = null,
        string? binarySubdirectory = "x64"
    )
    {
        var mock = Mocks.Create<FrontendToolchainGuard>(Root);
        mock.CallBase = true;

        mock.Setup(x => x.GetNvsNodeRoot()).Returns(nvsNodeRoot).Verifiable();
        mock.Setup(x => x.GetNvsBinarySubdirectory()).Returns(binarySubdirectory).Verifiable();
        mock.Setup(x => x.ReadNodeVersion()).Returns(nodeVersion).Verifiable();

        return mock;
    }

    #region PrependToPath Tests

    [Fact]
    public void PrependToPath_WhenDirectoryIsNew_PrependsIt()
    {
        var directory = Path.Combine(Root, "node");
        var path = $"a{Path.PathSeparator}b";

        var result = FrontendToolchainGuard.PrependToPath(path, directory);

        Assert.Equal($"{directory}{Path.PathSeparator}{path}", result);
    }

    [Fact]
    public void PrependToPath_WhenDirectoryIsPresentWithOtherCasing_ReturnsPathUnchanged()
    {
        var directory = Path.Combine(Root, "node");
        var path = $"a{Path.PathSeparator}{directory.ToUpperInvariant()}";

        var result = FrontendToolchainGuard.PrependToPath(path, directory);

        Assert.Equal(path, result);
    }

    [Fact]
    public void PrependToPath_WhenPathIsEmpty_ReturnsDirectory()
    {
        var directory = Path.Combine(Root, "node");

        var result = FrontendToolchainGuard.PrependToPath(string.Empty, directory);

        Assert.Equal(directory, result);
    }

    #endregion

    #region FormatMessage Tests

    [Fact]
    public void FormatMessage_WhenGivenProblems_ListsEachProblemAndNamesTheRepairCommand()
    {
        var result = FrontendToolchainGuard.FormatMessage(["first problem", "second problem"]);

        Assert.Equal(
            "The frontend toolchain is not ready, so the frontend resources would fail to start:\n"
                + "- first problem\n"
                + "- second problem\n"
                + "Run ./build/frontend-install.ps1 to repair it, then start the AppHost again.",
            result
        );
    }

    #endregion

    #region EnsureReady Tests

    [Fact]
    public void EnsureReady_WhenToolchainIsReady_DoesNotThrow()
    {
        CreateFrontend();
        var guard = CreateGuard("v26.1.0");

        guard.Object.EnsureReady();
    }

    [Fact]
    public void EnsureReady_WhenNodeIsMissing_ThrowsWithRepairCommand()
    {
        CreateFrontend();
        var guard = CreateGuard(nodeVersion: null);

        var exception = Assert.Throws<InvalidOperationException>(() => guard.Object.EnsureReady());

        Assert.Contains("Node.js 26", exception.Message, StringComparison.Ordinal);
        Assert.Contains(
            "./build/frontend-install.ps1",
            exception.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void EnsureReady_WhenNodeIsAnotherMajor_ThrowsWithActualVersion()
    {
        CreateFrontend();
        var guard = CreateGuard("v24.1.0");

        var exception = Assert.Throws<InvalidOperationException>(() => guard.Object.EnsureReady());

        Assert.Contains("v24.1.0", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureReady_WhenPnpmDiffers_ThrowsWithInstalledPnpm()
    {
        CreateFrontend(modulesText: """{"packageManager":"pnpm@9.12.0"}""");
        var guard = CreateGuard("v26.1.0");

        var exception = Assert.Throws<InvalidOperationException>(() => guard.Object.EnsureReady());

        Assert.Contains("pnpm@9.12.0", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureReady_WhenLockfileChanged_ThrowsWithLockfileName()
    {
        CreateFrontend(lockText: LockText + "packages:\n  left-pad@1.0.0: {}\n");
        var guard = CreateGuard("v26.1.0");

        var exception = Assert.Throws<InvalidOperationException>(() => guard.Object.EnsureReady());

        Assert.Contains("pnpm-lock.yaml", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureReady_WhenSeveralProblemsExist_ReportsThemInOneMessage()
    {
        CreateFrontend(
            modulesText: """{"packageManager":"pnpm@9.12.0"}""",
            lockText: LockText + "packages:\n  left-pad@1.0.0: {}\n"
        );
        var guard = CreateGuard("v24.1.0");

        var exception = Assert.Throws<InvalidOperationException>(() => guard.Object.EnsureReady());

        Assert.Contains("v24.1.0", exception.Message, StringComparison.Ordinal);
        Assert.Contains("pnpm@9.12.0", exception.Message, StringComparison.Ordinal);
        Assert.Contains("pnpm-lock.yaml changed", exception.Message, StringComparison.Ordinal);
        Assert.Single(
            exception.Message.Split('\n'),
            line => line.StartsWith("Run ", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void EnsureReady_WhenNvsHasThePinnedMajor_PrependsItToPath()
    {
        CreateFrontend();
        var nvsNodeRoot = Path.Combine(Root, "nvs", "node");
        var nodeDirectory = Path.Combine(nvsNodeRoot, "26.1.0", "x64");
        Directory.CreateDirectory(nodeDirectory);
        const string oldPath = "old-path";
        var guard = CreateGuard("v26.1.0", nvsNodeRoot);

        guard.Setup(x => x.GetPath()).Returns(oldPath).Verifiable();
        guard.Setup(x => x.SetPath($"{nodeDirectory}{Path.PathSeparator}{oldPath}")).Verifiable();

        guard.Object.EnsureReady();
    }

    [Fact]
    public void EnsureReady_WhenNvsHasNoInstallOfThePinnedMajor_DoesNotChangePath()
    {
        CreateFrontend();
        var nvsNodeRoot = Path.Combine(Root, "nvs", "node");
        Directory.CreateDirectory(Path.Combine(nvsNodeRoot, "24.1.0", "x64"));
        var guard = CreateGuard("v26.1.0", nvsNodeRoot);

        guard.Setup(x => x.SetPath(It.IsAny<string>())).Verifiable(Times.Never());

        guard.Object.EnsureReady();
    }

    [Fact]
    public void EnsureReady_WhenThereIsNoNvsBinarySubdirectory_DoesNotChangePath()
    {
        CreateFrontend();
        var nvsNodeRoot = Path.Combine(Root, "nvs", "node");
        Directory.CreateDirectory(Path.Combine(nvsNodeRoot, "26.1.0", "x64"));
        var guard = CreateGuard("v26.1.0", nvsNodeRoot, binarySubdirectory: null);

        guard.Setup(x => x.SetPath(It.IsAny<string>())).Verifiable(Times.Never());

        guard.Object.EnsureReady();
    }

    [Fact]
    public void EnsureReady_WhenThereIsNoNvsRoot_DoesNotChangePath()
    {
        CreateFrontend();
        var guard = CreateGuard("v26.1.0");

        guard.Setup(x => x.SetPath(It.IsAny<string>())).Verifiable(Times.Never());

        guard.Object.EnsureReady();
    }

    #endregion
}
