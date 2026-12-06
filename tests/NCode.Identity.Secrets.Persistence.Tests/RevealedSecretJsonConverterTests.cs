// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using NCode.Buffers;

namespace NCode.Identity.Secrets.Persistence;

public class RevealedSecretJsonConverterTests : BaseTests
{
    private static JsonSerializerOptions Options { get; } =
        new() { Converters = { new RevealedSecretJsonConverter() } };

    [Fact]
    public void Write_WritesTheCharactersAsAJsonString()
    {
        using var secret = Secret.Create("abc-_123".AsSpan());

        var json = JsonSerializer.Serialize(secret, Options);

        Assert.Equal("\"abc-_123\"", json);
    }

    [Fact]
    public void Read_ReadsAJsonStringIntoASecret()
    {
        using var secret = JsonSerializer.Deserialize<Secret<char>>("\"abc-_123\"", Options);

        Assert.NotNull(secret);
        Assert.Equal("abc-_123", new string(secret.Reveal()));
    }

    [Fact]
    public void Read_UnescapesTheString()
    {
        using var secret = JsonSerializer.Deserialize<Secret<char>>("\"a\\u002Db\"", Options);

        Assert.NotNull(secret);
        Assert.Equal("a-b", new string(secret.Reveal()));
    }

    [Fact]
    public void Read_WhenNotAString_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<Secret<char>>("123", Options)
        );
    }
}
