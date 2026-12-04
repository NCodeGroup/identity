// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NCode.Buffers;
using NCode.Disposables;
using NCode.Identity.Jose.Algorithms;
using NCode.Identity.Jose.Exceptions;
using NCode.Identity.Secrets.Keys;

namespace NCode.Identity.Jose;

/// <summary>
/// Provides a default implementation for the <see cref="IJoseSerializer"/> interface.
/// </summary>
/// <param name="optionsAccessor">An accessor that provides <see cref="JoseSerializerOptions"/>.</param>
/// <param name="algorithmCollectionProvider">An <see cref="IAlgorithmCollectionProvider"/> that provides a collection of <see cref="Algorithm"/> instances.</param>
internal partial class JoseSerializer(
    IOptions<JoseSerializerOptions> optionsAccessor,
    IAlgorithmCollectionProvider algorithmCollectionProvider
) : IJoseSerializer
{
    private const int JwsSegmentCount = 3;
    private const int JweSegmentCount = 5;

    /// <summary>
    /// Provides the ability to decode binary data from Base64Url encoding using memory pooling.
    /// </summary>
    /// <param name="chars">The base64url data to decode.</param>
    /// <param name="isSensitive">Indicates whether the buffer should be pinned during it's lifetime and securely zeroed when returned.</param>
    /// <param name="bytes">When this method returns, contains the decoded data.</param>
    /// <returns>An <see cref="IDisposable"/> that manages the lifetime of the lease.</returns>
    /// <exception cref="JoseException"><paramref name="chars"/> is not valid base64url.</exception>
    public static IDisposable DecodeBase64Url(
        ReadOnlySpan<char> chars,
        bool isSensitive,
        out ReadOnlySpan<byte> bytes
    )
    {
        try
        {
            var lease = BinaryTextEncoding.RentDecoded(
                chars,
                BinaryTextFormat.Base64UrlStrict,
                isSensitive,
                out Span<byte> decoded
            );
            bytes = decoded;
            return lease;
        }
        catch (FormatException exception)
        {
            throw InvalidBase64Url(exception);
        }
    }

    /// <summary>
    /// Provides the ability to decode binary data from Base64Url encoding using memory pooling, into a buffer that can
    /// live across an <c>await</c>.
    /// </summary>
    /// <param name="chars">The base64url data to decode.</param>
    /// <param name="isSensitive">Indicates whether the buffer should be pinned during it's lifetime and securely zeroed when returned.</param>
    /// <param name="bytes">When this method returns, contains the decoded data.</param>
    /// <returns>An <see cref="IDisposable"/> that manages the lifetime of the lease.</returns>
    /// <exception cref="JoseException"><paramref name="chars"/> is not valid base64url.</exception>
    internal static IDisposable DecodeBase64UrlToMemory(
        ReadOnlySpan<char> chars,
        bool isSensitive,
        out ReadOnlyMemory<byte> bytes
    )
    {
        try
        {
            var lease = BinaryTextEncoding.RentDecoded(
                chars,
                BinaryTextFormat.Base64UrlStrict,
                isSensitive,
                out Memory<byte> decoded
            );
            bytes = decoded;
            return lease;
        }
        catch (FormatException exception)
        {
            throw InvalidBase64Url(exception);
        }
    }

    /// <summary>
    /// Decodes binary data from Base64Url encoding into the specified buffer writer.
    /// </summary>
    /// <param name="chars">The base64url data to decode.</param>
    /// <param name="writer">The buffer writer that receives the decoded data.</param>
    /// <exception cref="JoseException"><paramref name="chars"/> is not valid base64url.</exception>
    internal static void DecodeBase64Url(ReadOnlySpan<char> chars, IBufferWriter<byte> writer)
    {
        try
        {
            BinaryTextEncoding.WriteDecoded(chars, BinaryTextFormat.Base64UrlStrict, writer);
        }
        catch (FormatException exception)
        {
            throw InvalidBase64Url(exception);
        }
    }

    private const string InvalidBase64UrlMessage =
        "The JOSE token contains a segment that is not valid base64url.";

    private static JoseException InvalidBase64Url(FormatException exception) =>
        new(InvalidBase64UrlMessage, exception);

    private JoseSerializerOptions JoseSerializerOptions { get; } = optionsAccessor.Value;

    private IAlgorithmCollectionProvider AlgorithmCollectionProvider { get; } =
        algorithmCollectionProvider;

    private IAlgorithmCollection AlgorithmCollection => AlgorithmCollectionProvider.Collection;

    private TAlgorithm AssertEnabled<TAlgorithm>(TAlgorithm algorithm)
        where TAlgorithm : Algorithm
    {
        var code = algorithm.Code;
        if (JoseSerializerOptions.DisabledAlgorithms.Contains(code))
            throw new JoseInvalidAlgorithmException($"The algorithm '{code}' is disabled.");

        return algorithm;
    }

    /// <inheritdoc />
    public JoseToken Parse(string token)
    {
        if (IsJsonSerialized(token))
            return ParseJson(token);

        var tokenSpan = token.AsSpan();
        Span<Range> ranges = stackalloc Range[JweSegmentCount + 1];
        var count = tokenSpan.Split(ranges, '.');
        var protectionType = count switch
        {
            JwsSegmentCount => JoseProtectionTypes.Jws,
            JweSegmentCount => JoseProtectionTypes.Jwe,
            _ => throw new JoseException(
                "The specified value does not represent a valid JOSE token in compact form."
            ),
        };

        var segments = new ReadOnlyMemory<char>[count];
        for (var i = 0; i < count; i++)
            segments[i] = token.AsMemory(ranges[i]);

        var header = DeserializeHeader(segments[0].Span);
        return new CompactJwt(protectionType, header, token, segments);
    }

    private static JsonElement DeserializeHeader(ReadOnlySpan<char> encodedHeader)
    {
        using var _ = DecodeBase64Url(encodedHeader, isSensitive: false, out var utf8Json);
        return JsonElement.Parse(utf8Json);
    }

    /// <inheritdoc />
    public async ValueTask DecodeAsync(
        JoseToken token,
        SecretKey secretKey,
        IBufferWriter<byte> payload,
        CancellationToken cancellationToken
    )
    {
        switch (token)
        {
            case CompactJwt compactJwt:
                await DecodeCompactAsync(compactJwt, secretKey, payload, cancellationToken);
                break;

            case JsonJwt jsonJwt:
                await DecodeJsonAsync(jsonJwt, secretKey, payload, cancellationToken);
                break;

            default:
                var tokenTypeName = token.GetType().Name;
                throw new JoseException($"The token type '{tokenTypeName}' is not supported.");
        }
    }

    private async ValueTask DecodeCompactAsync(
        CompactJwt compactJwt,
        SecretKey secretKey,
        IBufferWriter<byte> payload,
        CancellationToken cancellationToken
    )
    {
        switch (compactJwt.ProtectionType)
        {
            case JoseProtectionTypes.Jws:
                DecodeJws(compactJwt, secretKey, payload);
                break;

            case JoseProtectionTypes.Jwe:
                await DecryptJweAsync(compactJwt, secretKey, payload, cancellationToken);
                break;

            default:
                throw new InvalidOperationException();
        }
    }

    /// <inheritdoc />
    public async ValueTask<string> DecodeAsync(
        JoseToken token,
        SecretKey secretKey,
        CancellationToken cancellationToken
    )
    {
        using var payloadBuffer = BufferFactory.CreatePooledBufferWriter(isSensitive: true);
        await DecodeAsync(token, secretKey, payloadBuffer, cancellationToken);
        return DecodeUtf8(payloadBuffer.AsReadOnlySequence);
    }

    /// <inheritdoc />
    public ValueTask<string> DecodeAsync(
        string token,
        SecretKey secretKey,
        CancellationToken cancellationToken
    )
    {
        var parsedToken = Parse(token);
        return DecodeAsync(parsedToken, secretKey, cancellationToken);
    }

    private static string DecodeUtf8(ReadOnlySequence<byte> byteSequence)
    {
        using var charBuffer = BufferFactory.CreatePooledBufferWriter<char>(isSensitive: true);
        SecureEncoding.UTF8.GetChars(byteSequence, charBuffer);
        return charBuffer.AsReadOnlySequence.ToString();
    }

    /// <inheritdoc />
    public ValueTask<T?> DeserializeAsync<T>(
        JoseToken token,
        SecretKey secretKey,
        CancellationToken cancellationToken
    ) => DeserializeAsync<T>(token, secretKey, jsonOptions: null, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<T?> DeserializeAsync<T>(
        JoseToken token,
        SecretKey secretKey,
        JsonSerializerOptions? jsonOptions,
        CancellationToken cancellationToken
    )
    {
        using var payloadBuffer = BufferFactory.CreatePooledBufferWriter(isSensitive: true);
        await DecodeAsync(token, secretKey, payloadBuffer, cancellationToken);
        return Deserialize<T>(payloadBuffer.AsReadOnlySequence, jsonOptions);
    }

    /// <inheritdoc />
    public ValueTask<T?> DeserializeAsync<T>(
        string token,
        SecretKey secretKey,
        CancellationToken cancellationToken
    )
    {
        var parsedToken = Parse(token);
        return DeserializeAsync<T>(parsedToken, secretKey, jsonOptions: null, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<T?> DeserializeAsync<T>(
        string token,
        SecretKey secretKey,
        JsonSerializerOptions? jsonOptions,
        CancellationToken cancellationToken
    )
    {
        var parsedToken = Parse(token);
        return DeserializeAsync<T>(parsedToken, secretKey, jsonOptions, cancellationToken);
    }

    private T? Deserialize<T>(
        ReadOnlySequence<byte> byteSequence,
        JsonSerializerOptions? jsonOptions
    )
    {
        var options = jsonOptions ?? JoseSerializerOptions.JsonSerializerOptions;
        var readerOptions = new JsonReaderOptions
        {
            AllowTrailingCommas = options.AllowTrailingCommas,
            CommentHandling = options.ReadCommentHandling,
            MaxDepth = options.MaxDepth,
        };
        var reader = new Utf8JsonReader(byteSequence, readerOptions);
        return JsonSerializer.Deserialize<T>(ref reader, options);
    }

    /// <inheritdoc />
    public void VerifyJws(JoseToken token, SecretKey secretKey, ReadOnlySpan<byte> detachedPayload)
    {
        switch (token)
        {
            case CompactJwt compactJwt:
                VerifyJwsCompact(compactJwt, secretKey, detachedPayload);
                break;

            case JsonJwt jsonJwt:
                VerifyJwsJson(jsonJwt, secretKey, detachedPayload);
                break;

            default:
                var tokenTypeName = token.GetType().Name;
                throw new JoseException($"The token type '{tokenTypeName}' is not supported.");
        }
    }

    /// <inheritdoc />
    public void VerifyJws(JoseToken token, SecretKey secretKey, ReadOnlySpan<char> detachedPayload)
    {
        using var lease = SecureEncoding.UTF8.RentBytes(
            detachedPayload,
            isSensitive: false,
            out Span<byte> bytes
        );
        VerifyJws(token, secretKey, bytes);
    }

    /// <inheritdoc />
    public void VerifyJws<T>(JoseToken token, SecretKey secretKey, T detachedPayload) =>
        VerifyJws(token, secretKey, detachedPayload, jsonOptions: null);

    /// <inheritdoc />
    public void VerifyJws<T>(
        JoseToken token,
        SecretKey secretKey,
        T detachedPayload,
        JsonSerializerOptions? jsonOptions
    )
    {
        using var _ = SerializeToUtf8(detachedPayload, jsonOptions, out var bytes);
        VerifyJws(token, secretKey, bytes);
    }

    /// <inheritdoc />
    public void VerifyJws(string token, SecretKey secretKey, ReadOnlySpan<byte> detachedPayload)
    {
        var parsedToken = Parse(token);
        VerifyJws(parsedToken, secretKey, detachedPayload);
    }

    /// <inheritdoc />
    public void VerifyJws(string token, SecretKey secretKey, ReadOnlySpan<char> detachedPayload)
    {
        var parsedToken = Parse(token);
        VerifyJws(parsedToken, secretKey, detachedPayload);
    }

    /// <inheritdoc />
    public void VerifyJws<T>(string token, SecretKey secretKey, T detachedPayload)
    {
        var parsedToken = Parse(token);
        VerifyJws(parsedToken, secretKey, detachedPayload, jsonOptions: null);
    }

    /// <inheritdoc />
    public void VerifyJws<T>(
        string token,
        SecretKey secretKey,
        T detachedPayload,
        JsonSerializerOptions? jsonOptions
    )
    {
        var parsedToken = Parse(token);
        VerifyJws(parsedToken, secretKey, detachedPayload, jsonOptions);
    }

    /// <summary>
    /// Provides the ability to serialize a value to UTF8 using memory pooling.
    /// String values are encoded as UTF8 bytes.
    /// Objects are serialized as JSON.
    /// </summary>
    /// <param name="value">The value to serialize.</param>
    /// <param name="options">The options to control JSON serialization behavior.</param>
    /// <param name="bytes">When this method returns, contains the UTF8 bytes from the serialized value.</param>
    /// <typeparam name="T">The type of the value to serialize.</typeparam>
    /// <returns>An <see cref="IDisposable"/> that controls the lifetime of the serialized bytes from a memory pool.</returns>
    public IDisposable SerializeToUtf8<T>(
        T value,
        JsonSerializerOptions? options,
        out ReadOnlySpan<byte> bytes
    )
    {
        if (value is string stringValue)
        {
            return Encode(SecureEncoding.UTF8, stringValue, out bytes);
        }

        var buffer = BufferFactory.CreateContiguousBufferWriter(isSensitive: true, 1024);

        try
        {
            using (var writer = new Utf8JsonWriter(buffer))
            {
                JsonSerializer.Serialize(
                    writer,
                    value,
                    options ?? JoseSerializerOptions.JsonSerializerOptions
                );
            }

            bytes = buffer.WrittenSpan;
            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private static void EncodeJose(
        bool b64,
        ReadOnlySequence<byte> bytes,
        IBufferWriter<char> writer
    )
    {
        if (b64)
        {
            using var lease = bytes.GetSpanLease(isSensitive: true);
            EncodeBase64Url(lease.Span, writer);
        }
        else
        {
            SecureEncoding.UTF8.GetChars(bytes, writer);
        }
    }

    /// <summary>
    /// Writes the base64url text, without padding, of <paramref name="bytes"/> to <paramref name="writer"/>.
    /// </summary>
    /// <param name="bytes">The bytes to encode; the caller owns and zeroes them.</param>
    /// <param name="writer">The writer that receives the characters.</param>
    private static void EncodeBase64Url(ReadOnlySpan<byte> bytes, IBufferWriter<char> writer)
    {
        BinaryTextEncoding.WriteEncoded(bytes, BinaryTextFormat.Base64UrlStrict, writer);
    }

    private IDisposable EncodeJose<T>(bool b64, T value, out ReadOnlySpan<char> chars)
    {
        using var _ = SerializeToUtf8(value, options: null, out var bytes);
        return EncodeJose(b64, bytes, out chars);
    }

    private static IDisposable EncodeJose(
        bool b64,
        ReadOnlySpan<byte> bytes,
        out ReadOnlySpan<char> chars
    )
    {
        var byteCount = bytes.Length;
        if (byteCount == 0)
        {
            chars = ReadOnlySpan<char>.Empty;
            return Disposable.Empty;
        }

        var buffer = BufferFactory.CreatePooledBufferWriter<char>(isSensitive: true);
        try
        {
            if (b64)
            {
                var charCount = BinaryTextEncoding.GetEncodedLength(
                    byteCount,
                    BinaryTextFormat.Base64UrlStrict
                );
                var span = buffer.GetSpan(charCount);

                var result = BinaryTextEncoding.TryEncode(
                    bytes,
                    BinaryTextFormat.Base64UrlStrict,
                    span,
                    out var charsWritten
                );
                buffer.Advance(charsWritten);
                Debug.Assert(result);

                chars = span[..charsWritten];
            }
            else
            {
                var charCount = SecureEncoding.UTF8.GetMaxCharCount(byteCount);
                var span = buffer.GetSpan(charCount);

                var charsWritten = SecureEncoding.UTF8.GetChars(bytes, span);
                buffer.Advance(charsWritten);

                chars = span[..charsWritten];
            }

            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private static IDisposable Encode(
        Encoding encoding,
        ReadOnlySpan<char> chars,
        out ReadOnlySpan<byte> bytes
    )
    {
        var byteLease = encoding.RentBytes(chars, isSensitive: true, out Span<byte> span);
        bytes = span;
        return byteLease;
    }

    private static void WriteCompactSegment(
        ReadOnlySpan<char> chars,
        IBufferWriter<char> writer,
        bool addDot = true
    )
    {
        var charCount = chars.Length;
        var dotLength = addDot ? 1 : 0;

        var span = writer.GetSpan(charCount + dotLength);
        chars.CopyTo(span);

        if (addDot)
        {
            span[charCount] = '.';
        }

        writer.Advance(charCount + dotLength);
    }

    private static void WriteCompactSegment(
        ReadOnlySequence<byte> bytes,
        IBufferWriter<char> writer,
        bool addDot = true,
        bool b64 = true
    )
    {
        EncodeJose(b64, bytes, writer);

        if (addDot)
        {
            writer.GetSpan(1)[0] = '.';
            writer.Advance(1);
        }
    }

    private static ReadOnlySpan<char> WriteCompactSegment(
        ReadOnlySpan<byte> bytes,
        IBufferWriter<char> writer,
        bool addDot = true,
        bool b64 = true
    )
    {
        var byteCount = bytes.Length;
        var dotLength = addDot ? 1 : 0;

        int encodeCount;
        Span<char> chars;

        if (b64)
        {
            encodeCount = BinaryTextEncoding.GetEncodedLength(
                byteCount,
                BinaryTextFormat.Base64UrlStrict
            );
            chars = writer.GetSpan(encodeCount + dotLength);

            var result = BinaryTextEncoding.TryEncode(
                bytes,
                BinaryTextFormat.Base64UrlStrict,
                chars,
                out var charsWritten
            );
            Debug.Assert(result && charsWritten == encodeCount);
        }
        else
        {
            var maxCharCount = SecureEncoding.UTF8.GetMaxCharCount(byteCount);
            chars = writer.GetSpan(maxCharCount + dotLength);

            var charsWritten = SecureEncoding.UTF8.GetChars(bytes, chars);
            Debug.Assert(charsWritten <= maxCharCount);

            encodeCount = charsWritten;
        }

        if (addDot)
        {
            chars[encodeCount] = '.';
        }

        var totalLength = encodeCount + dotLength;
        writer.Advance(totalLength);
        return chars[..totalLength];
    }
}
