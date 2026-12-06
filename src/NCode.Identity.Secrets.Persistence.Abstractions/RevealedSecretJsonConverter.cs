// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;
using JetBrains.Annotations;
using NCode.Buffers;

namespace NCode.Identity.Secrets.Persistence;

/// <summary>
/// Converts a <see cref="Secret{T}"/> of characters to and from a JSON string: it writes the secret's characters
/// straight to the writer and reads a string into a new secret, so the text is never held in a <see cref="string"/>.
/// The caller disposes a secret it reads.
/// </summary>
// See ADR-1050.
[PublicAPI]
public sealed class RevealedSecretJsonConverter : JsonConverter<Secret<char>>
{
    /// <inheritdoc />
    public override Secret<char> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("A revealed secret must be a JSON string.");
        }

        var maxLength = reader.HasValueSequence
            ? checked((int)reader.ValueSequence.Length)
            : reader.ValueSpan.Length;

        using var lease = BufferFactory.Rent<char>(
            maxLength,
            isSensitive: true,
            out Span<char> buffer
        );

        var length = reader.CopyString(buffer);
        ReadOnlySpan<char> text = buffer[..length];
        return Secret.Create(text);
    }

    /// <inheritdoc />
    public override void Write(
        Utf8JsonWriter writer,
        Secret<char> value,
        JsonSerializerOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        var chars = value.Reveal();
        writer.WriteStringValue(chars);
    }
}
