// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using NCode.Buffers;

namespace NCode.Identity.Server.OpenApi;

// See ADR-1050.
/// <summary>
/// Describes a <see cref="Secret{T}"/> of characters, which a JSON converter writes as a string, as a string inlined in
/// the property that carries it, so the OpenAPI document never exposes the secret's own members.
/// </summary>
internal sealed class RevealedSecretSchemaTransformer : IOpenApiSchemaTransformer
{
    /// <summary>
    /// Creates the reference ID of a type's schema component: <see langword="null"/> for a <see cref="Secret{T}"/> of
    /// characters, which inlines its schema, and the default ID for every other type.
    /// </summary>
    /// <param name="jsonTypeInfo">The JSON contract of the type.</param>
    /// <returns>The reference ID, or <see langword="null"/> to inline the type's schema.</returns>
    public static string? CreateSchemaReferenceId(JsonTypeInfo jsonTypeInfo) =>
        jsonTypeInfo.Type == typeof(Secret<char>)
            ? null
            : OpenApiOptions.CreateDefaultSchemaReferenceId(jsonTypeInfo);

    /// <inheritdoc />
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (context.JsonTypeInfo.Type != typeof(Secret<char>))
        {
            return Task.CompletedTask;
        }

        var isNullable = schema.Type is { } type && type.HasFlag(JsonSchemaType.Null);
        schema.Type = isNullable
            ? JsonSchemaType.Null | JsonSchemaType.String
            : JsonSchemaType.String;
        schema.Properties = null;
        schema.Required = null;
        schema.AdditionalProperties = null;
        return Task.CompletedTask;
    }
}
