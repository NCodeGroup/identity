// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using NCode.Buffers;
using NCode.Identity.OpenId.LocalDev.DevelopmentSecrets;

namespace NCode.Identity.OpenId.LocalDev.Tests.DevelopmentSecrets;

public class ConformanceSeedSecretsTests : IDisposable
{
    private string Root { get; } = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    // The golden fixture that build/tests/conformance-seed-credentials.tests.ps1 also reads, and the reference host's
    // conformance overlay; the project copies both beside the test assembly.
    private static string GoldenFixturePath { get; } =
        Path.Combine(
            AppContext.BaseDirectory,
            "DevelopmentSecrets",
            "conformance-seed-golden.json"
        );

    private const string ExistingPassword = "existing-password";

    private static string ConformanceSettingsPath { get; } =
        Path.Combine(
            AppContext.BaseDirectory,
            "DevelopmentSecrets",
            "appsettings.Conformance.json"
        );

    private string ReadFile(string fileName)
    {
        var path = Path.Combine(Root, fileName);
        return File.ReadAllText(path, SecureEncoding.UTF8);
    }

    private static JsonElement ReadJson(string path)
    {
        var json = File.ReadAllText(path, SecureEncoding.UTF8);
        return JsonElement.Parse(json);
    }

    private static SortedDictionary<string, string> ReadStringMap(JsonElement element)
    {
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            map[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        return map;
    }

    #region ClientIds Tests

    [Fact]
    public void ClientIds_Always_AreTheOverlayClientsThatAuthenticateWithAClientSecret()
    {
        var clients = ReadJson(ConformanceSettingsPath)
            .GetProperty("ConformanceSeed")
            .GetProperty("Clients");

        // A client that names no method uses client_secret_basic, the seed's default.
        var expected = new List<string>();
        foreach (var client in clients.EnumerateObject())
        {
            var method = client.Value.TryGetProperty("TokenEndpointAuthMethod", out var value)
                ? value.GetString()
                : null;
            if (
                string.IsNullOrEmpty(method)
                || method.StartsWith("client_secret_", StringComparison.Ordinal)
            )
            {
                expected.Add(client.Name);
            }
        }

        Assert.Equal(
            expected.Order(StringComparer.Ordinal),
            ConformanceSeedSecrets.ClientIds.Order(StringComparer.Ordinal)
        );
    }

    #endregion

    #region GetEnvironment Tests

    [Fact]
    public void GetEnvironment_ForTheGoldenFixtureFiles_ReturnsTheGoldenFixtureEnvironment()
    {
        var golden = ReadJson(GoldenFixturePath);
        Directory.CreateDirectory(Root);
        var files = ReadStringMap(golden.GetProperty("files"));
        foreach (var (fileName, text) in files)
        {
            var path = Path.Combine(Root, fileName);
            File.WriteAllText(path, text, SecureEncoding.UTF8);
        }
        var expected = ReadStringMap(golden.GetProperty("environment"));

        var environment = ConformanceSeedSecrets.GetEnvironment(Root);

        Assert.Equal(
            expected,
            new SortedDictionary<string, string>(environment.ToDictionary(), StringComparer.Ordinal)
        );
        Assert.Equal(files.Count, Directory.GetFiles(Root).Length);
    }

    [Fact]
    public void GetEnvironment_Always_ConfiguresEachClientSecretAndTheTestUserPassword()
    {
        var environment = ConformanceSeedSecrets.GetEnvironment(Root);

        // The names are the contract the host and the runner share, so they are written out rather than taken from
        // the class under test.
        Assert.Equal(
            [
                "ConformanceSeed__Clients__client-secret-post__ClientSecret",
                "ConformanceSeed__Clients__client2__ClientSecret",
                "ConformanceSeed__Clients__client__ClientSecret",
                "ConformanceSeed__TestUserPassword",
            ],
            environment.Keys.Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public void GetEnvironment_Always_ConfiguresTheClientSecretAsTheBase64UrlOfTheFileText()
    {
        var environment = ConformanceSeedSecrets.GetEnvironment(Root);

        var fileName = ConformanceSeedSecrets.GetClientSecretFileName("client2");
        var fileText = ReadFile(fileName);
        var fileBytes = SecureEncoding.UTF8.GetBytes(fileText);
        var expected = BinaryTextEncoding.EncodeToString(
            fileBytes,
            BinaryTextFormat.Base64UrlStrict
        );
        var variable = ConformanceSeedSecrets.GetClientSecretVariable("client2");
        Assert.Equal(expected, environment[variable]);
    }

    [Fact]
    public void GetEnvironment_Always_ConfiguresTheTestUserPasswordAsTheFileText()
    {
        var environment = ConformanceSeedSecrets.GetEnvironment(Root);

        var fileText = ReadFile(ConformanceSeedSecrets.TestUserPasswordFileName);
        Assert.Equal(fileText, environment[ConformanceSeedSecrets.TestUserPasswordVariable]);
    }

    [Fact]
    public void GetEnvironment_WhenTheFilesAreMissing_GeneratesA43CharacterPassword()
    {
        ConformanceSeedSecrets.GetEnvironment(Root);

        var fileText = ReadFile(ConformanceSeedSecrets.TestUserPasswordFileName);
        Assert.Equal(43, fileText.Length);
    }

    [Fact]
    public void GetEnvironment_Always_GeneratesADistinctSecretPerClient()
    {
        var environment = ConformanceSeedSecrets.GetEnvironment(Root);

        Assert.Equal(
            environment.Count,
            environment.Values.Distinct(StringComparer.Ordinal).Count()
        );
    }

    [Fact]
    public void GetEnvironment_WhenCalledTwice_ReturnsTheSameValues()
    {
        var first = ConformanceSeedSecrets.GetEnvironment(Root);

        var second = ConformanceSeedSecrets.GetEnvironment(Root);

        Assert.Equal(first, second);
    }

    [Fact]
    public void GetEnvironment_WhenAFileExists_KeepsItsValue()
    {
        Directory.CreateDirectory(Root);
        var path = Path.Combine(Root, ConformanceSeedSecrets.TestUserPasswordFileName);
        File.WriteAllText(path, ExistingPassword, SecureEncoding.UTF8);

        var environment = ConformanceSeedSecrets.GetEnvironment(Root);

        Assert.Equal(
            ExistingPassword,
            environment[ConformanceSeedSecrets.TestUserPasswordVariable]
        );
    }

    #endregion
}
