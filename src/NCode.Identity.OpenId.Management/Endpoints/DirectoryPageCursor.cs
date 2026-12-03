// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Text.Unicode;
using NCode.Buffers;
using NCode.Identity.Persistence.Stores;

namespace NCode.Identity.OpenId.Management.Endpoints;

/// <summary>
/// Protects the continuation of a global directory listing into the opaque cursor that a management caller passes back,
/// and reads the continuation again. The cursor is bound to the collection that it pages.
/// </summary>
// See ADR-1537.
internal static class DirectoryPageCursor
{
    /// <summary>
    /// The size in bytes of the buffer that an unprotected continuation is read into. A cursor whose continuation is
    /// longer does not unprotect, so the list starts; a directory continuation is a normalized identifier, far shorter.
    /// </summary>
    private const int ContinuationBufferSize = 1024;

    /// <summary>
    /// Protects the continuation of a directory page into an opaque, authenticated cursor.
    /// </summary>
    /// <param name="protector">The <see cref="IPageCursorProtector"/> that protects the continuation.</param>
    /// <param name="collection">The name of the collection that the cursor pages. The cursor is bound to it.</param>
    /// <param name="continuation">The continuation that the directory returned with the page.</param>
    /// <returns>The opaque cursor, which is safe to hand to a caller.</returns>
    public static string Protect(
        IPageCursorProtector protector,
        string collection,
        string continuation
    )
    {
        var bytes = SecureEncoding.UTF8.GetBytes(continuation);
        return protector.Protect(collection, bytes);
    }

    /// <summary>
    /// Reads the continuation of a directory page from a cursor.
    /// </summary>
    /// <param name="protector">The <see cref="IPageCursorProtector"/> that protected the continuation.</param>
    /// <param name="collection">The name of the collection that the cursor pages.</param>
    /// <param name="cursor">The cursor that a caller passed back, or <c>null</c> for the first page.</param>
    /// <returns>
    /// The continuation that the directory understands, or <c>null</c> when the cursor is null or empty, does not
    /// unprotect, holds no bytes, is not UTF-8 or was issued for another collection, so the list starts.
    /// </returns>
    public static string? UnprotectOrDefault(
        IPageCursorProtector protector,
        string collection,
        string? cursor
    )
    {
        if (string.IsNullOrEmpty(cursor))
            return null;

        Span<byte> buffer = stackalloc byte[ContinuationBufferSize];
        if (
            !protector.TryUnprotect(collection, cursor, buffer, out var bytesWritten)
            || bytesWritten <= 0
        )
            return null;

        var bytes = buffer[..bytesWritten];
        if (!Utf8.IsValid(bytes))
            return null;

        return SecureEncoding.UTF8.GetString(bytes);
    }
}
