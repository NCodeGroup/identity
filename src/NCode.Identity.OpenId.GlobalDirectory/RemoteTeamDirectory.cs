// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

namespace NCode.Identity.OpenId.GlobalDirectory;

/// <summary>
/// Provides the <see cref="ITeamDirectory"/> of a cell that reaches the global directory service over HTTP. Each method
/// is one call under <c>directory/v1/</c>: <c>POST teams/{teamId}/reserve</c>, <c>PUT teams/{teamId}/document</c>,
/// <c>POST teams/{teamId}/release</c>, <c>POST teams/{teamId}/retire</c>, <c>GET teams/{teamId}/retired</c>,
/// <c>GET teams/{teamId}/document</c>, <c>GET teams/changes?after=&amp;limit=</c> and
/// <c>GET retired-team-ids?limit=&amp;after=</c>. A <c>409</c> answer to a reservation is a conflict result, and a
/// <c>404</c> answer to a lookup means the team has no document or the identifier is not retired. Every failure of the
/// directory is a <see cref="DirectoryUnavailableException"/>.
/// </summary>
// See ADR-1411.
internal sealed class RemoteTeamDirectory(DirectoryHttpClient client) : ITeamDirectory
{
    private const string Prefix = "teams/";

    private DirectoryHttpClient Client { get; } = client;

    /// <inheritdoc />
    public async ValueTask<ReservationResult> ReserveAsync(
        string teamId,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrEmpty(teamId);

        var segment = DirectoryHttpClient.Segment(teamId);
        using var response = await Client.SendAsync(
            HttpMethod.Post,
            $"{Prefix}{segment}/reserve",
            body: null,
            cancellationToken
        );

        if (response.IsConflict)
        {
            var detail = response.ReadProblemDetail("The directory refused to reserve a team.");
            return ReservationResult.Conflict(detail);
        }

        response.EnsureSuccess("reserve a team");
        return ReservationResult.Reserved();
    }

    /// <inheritdoc />
    public async ValueTask PublishAsync(TeamDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        var segment = DirectoryHttpClient.Segment(document.TeamId);
        using var response = await Client.SendAsync(
            HttpMethod.Put,
            $"{Prefix}{segment}/document",
            document,
            cancellationToken
        );

        response.EnsureSuccess("publish a team document");
    }

    /// <inheritdoc />
    public async ValueTask ReleaseAsync(string teamId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(teamId);

        var segment = DirectoryHttpClient.Segment(teamId);
        using var response = await Client.SendAsync(
            HttpMethod.Post,
            $"{Prefix}{segment}/release",
            body: null,
            cancellationToken
        );

        response.EnsureSuccess("release a team");
    }

    /// <inheritdoc />
    public async ValueTask RetireAsync(string teamId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(teamId);

        var segment = DirectoryHttpClient.Segment(teamId);
        using var response = await Client.SendAsync(
            HttpMethod.Post,
            $"{Prefix}{segment}/retire",
            body: null,
            cancellationToken
        );

        response.EnsureSuccess("retire a team");
    }

    /// <inheritdoc />
    public async ValueTask<bool> IsTeamIdRetiredAsync(
        string teamId,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrEmpty(teamId);

        var segment = DirectoryHttpClient.Segment(teamId);
        using var response = await Client.SendAsync(
            HttpMethod.Get,
            $"{Prefix}{segment}/retired",
            body: null,
            cancellationToken
        );

        if (response.IsNotFound)
            return false;

        response.EnsureSuccess("look up a retired team identifier");
        return true;
    }

    /// <inheritdoc />
    public async ValueTask<TeamDocument?> GetOrDefaultAsync(
        string teamId,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrEmpty(teamId);

        var segment = DirectoryHttpClient.Segment(teamId);
        using var response = await Client.SendAsync(
            HttpMethod.Get,
            $"{Prefix}{segment}/document",
            body: null,
            cancellationToken
        );

        if (response.IsNotFound)
            return null;

        response.EnsureSuccess("get a team document");
        return response.Read<TeamDocument>();
    }

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<DirectoryChange>> ListChangesAsync(
        long after,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var path = FormattableString.Invariant($"{Prefix}changes?after={after}&limit={limit}");
        using var response = await Client.SendAsync(
            HttpMethod.Get,
            path,
            body: null,
            cancellationToken
        );

        response.EnsureSuccess("list the team changes");
        return response.Read<List<DirectoryChange>>();
    }

    /// <inheritdoc />
    public async ValueTask<DirectoryPage<RetiredTeamId>> ListRetiredTeamIdsAsync(
        string? continuation,
        int limit,
        CancellationToken cancellationToken
    )
    {
        var path = FormattableString.Invariant($"retired-team-ids?limit={limit}");
        if (continuation is not null)
        {
            var escaped = Uri.EscapeDataString(continuation);
            path = $"{path}&after={escaped}";
        }

        using var response = await Client.SendAsync(
            HttpMethod.Get,
            path,
            body: null,
            cancellationToken
        );

        response.EnsureSuccess("list the retired team identifiers");
        return response.Read<DirectoryPage<RetiredTeamId>>();
    }
}
