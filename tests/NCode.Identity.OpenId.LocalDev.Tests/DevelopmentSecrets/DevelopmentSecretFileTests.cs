// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Buffers;
using NCode.Identity.OpenId.LocalDev.DevelopmentSecrets;

namespace NCode.Identity.OpenId.LocalDev.Tests.DevelopmentSecrets;

public class DevelopmentSecretFileTests : IDisposable
{
    private const string FileName = "secret";

    private string Root { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private string WriteFile(string text)
    {
        Directory.CreateDirectory(Root);
        var path = Path.Combine(Root, FileName);
        File.WriteAllText(path, text, SecureEncoding.UTF8);
        return path;
    }

    #region Ensure Tests

    [Fact]
    public void Ensure_WhenDirectoryIsMissing_CreatesItAndTheFile()
    {
        var directory = Path.Combine(Root, "nested", "LocalDev");

        var path = DevelopmentSecretFile.Ensure(directory, FileName);

        Assert.Equal(Path.Combine(directory, FileName), path);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Ensure_WhenFileIsMissing_WritesA32ByteBase64UrlValue()
    {
        var path = DevelopmentSecretFile.Ensure(Root, FileName);

        var text = File.ReadAllText(path, SecureEncoding.UTF8);

        Assert.Equal(43, text.Length);
        Assert.Equal(
            32,
            BinaryTextEncoding.DecodeToArray(text, BinaryTextFormat.Base64UrlStrict).Length
        );
    }

    [Fact]
    public void Ensure_WhenFileExists_KeepsItsValue()
    {
        var existingPath = WriteFile("existing-secret");

        var path = DevelopmentSecretFile.Ensure(Root, FileName);

        Assert.Equal(existingPath, path);
        Assert.Equal("existing-secret", File.ReadAllText(path, SecureEncoding.UTF8));
    }

    [Fact]
    public void Ensure_WhenFileIsEmpty_ReplacesIt()
    {
        WriteFile(string.Empty);

        var path = DevelopmentSecretFile.Ensure(Root, FileName);

        var text = File.ReadAllText(path, SecureEncoding.UTF8);
        Assert.Equal(43, text.Length);
    }

    [Fact]
    public void Ensure_WhenCalledTwice_ReturnsTheSameValue()
    {
        var firstPath = DevelopmentSecretFile.Ensure(Root, FileName);
        var firstText = File.ReadAllText(firstPath, SecureEncoding.UTF8);

        var secondPath = DevelopmentSecretFile.Ensure(Root, FileName);
        var secondText = File.ReadAllText(secondPath, SecureEncoding.UTF8);

        Assert.Equal(firstPath, secondPath);
        Assert.Equal(firstText, secondText);
    }

    [Fact]
    public void Ensure_Always_LeavesNoTemporaryFile()
    {
        DevelopmentSecretFile.Ensure(Root, FileName);

        var files = Directory.GetFiles(Root);

        Assert.Single(files);
    }

    #endregion

    #region MoveIntoPlace Tests

    [Fact]
    public void MoveIntoPlace_WhenFileIsMissing_MovesTheNewFile()
    {
        Directory.CreateDirectory(Root);
        var temporaryPath = Path.Combine(Root, "new.tmp");
        File.WriteAllText(temporaryPath, "new-secret", SecureEncoding.UTF8);
        var path = Path.Combine(Root, FileName);

        DevelopmentSecretFile.MoveIntoPlace(temporaryPath, path);

        Assert.Equal("new-secret", File.ReadAllText(path, SecureEncoding.UTF8));
        Assert.False(File.Exists(temporaryPath));
    }

    [Fact]
    public void MoveIntoPlace_WhenAnotherAppHostMovedItsFileFirst_KeepsThatFileAndDeletesTheNewOne()
    {
        var path = WriteFile("winning-secret");
        var temporaryPath = Path.Combine(Root, "new.tmp");
        File.WriteAllText(temporaryPath, "losing-secret", SecureEncoding.UTF8);

        DevelopmentSecretFile.MoveIntoPlace(temporaryPath, path);

        Assert.Equal("winning-secret", File.ReadAllText(path, SecureEncoding.UTF8));
        Assert.False(File.Exists(temporaryPath));
    }

    #endregion

    #region ReadText Tests

    [Fact]
    public void ReadText_ReturnsTheFileText()
    {
        var path = WriteFile("file-text");

        var result = DevelopmentSecretFile.ReadText(path);

        Assert.Equal("file-text", result);
    }

    #endregion

    #region ReadBase64UrlEncoded Tests

    [Fact]
    public void ReadBase64UrlEncoded_ReturnsTheBase64UrlOfTheFileBytes()
    {
        var path = WriteFile("abc");

        var result = DevelopmentSecretFile.ReadBase64UrlEncoded(path);

        Assert.Equal("YWJj", result);
    }

    #endregion
}
