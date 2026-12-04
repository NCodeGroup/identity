// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;

namespace NCode.Identity.OpenId.GlobalDirectory.Server.Logging;

/// <summary>
/// Provides source-generated, strongly-typed log messages for the <c>NCode.Identity.OpenId.GlobalDirectory.Server</c>
/// package: each client assertion that the directory's token endpoint refuses, each read of the change feed that the
/// directory could not record, each prune of the expired tenant move offers that failed and each prune that deleted
/// them.
/// </summary>
[ExcludeFromCodeCoverage]
internal static partial class Log
{
    [LoggerMessage(
        EventId = EventIds.ClientAssertionRefused,
        Level = LogLevel.Information,
        Message = "The directory's token endpoint refused the client assertion of cell '{CellName}': {Reason}"
    )]
    internal static partial void ClientAssertionRefused(
        this ILogger logger,
        string cellName,
        string reason,
        Exception? exception
    );

    [LoggerMessage(
        EventId = EventIds.CellFeedReadNotRecorded,
        Level = LogLevel.Warning,
        Message = "The directory could not record the change feed read of cell '{CellName}'"
    )]
    internal static partial void CellFeedReadNotRecorded(
        this ILogger logger,
        string cellName,
        Exception exception
    );

    [LoggerMessage(
        EventId = EventIds.MoveOfferPruneFailed,
        Level = LogLevel.Warning,
        Message = "The directory could not prune the expired tenant move offers"
    )]
    internal static partial void MoveOfferPruneFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = EventIds.MoveOffersPruned,
        Level = LogLevel.Information,
        Message = "The directory deleted {Count} expired tenant move offers"
    )]
    internal static partial void MoveOffersPruned(this ILogger logger, int count);
}
