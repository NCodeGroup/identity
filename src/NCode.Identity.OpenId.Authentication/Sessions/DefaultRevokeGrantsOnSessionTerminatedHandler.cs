// Copyright © NCode Group
// SPDX-License-Identifier: Apache-2.0

using NCode.Identity.OpenId.Authentication.Persistence;
using NCode.Identity.OpenId.Persistence.Stores;
using NCode.Jose.Time;
using NCode.Mediator;

namespace NCode.Identity.OpenId.Authentication.Sessions;

/// <summary>
/// Handles <see cref="OnSessionTerminatedCommand"/> by revoking the terminated session's grants (which includes the
/// session grant itself, since it carries its own <c>sid</c>), or every grant the subject holds when the termination
/// is subject-wide (such as a global sign-out). The revocation reads the grants again and retries when it loses a
/// concurrency race. Runs at high priority so revocation happens before notification side effects.
/// </summary>
internal class DefaultRevokeGrantsOnSessionTerminatedHandler(
    TimeProvider timeProvider,
    IPersistedGrantService persistedGrantService
) : ICommandHandler<OnSessionTerminatedCommand>, ISupportMediatorPriority
{
    private TimeProvider TimeProvider { get; } = timeProvider;
    private IPersistedGrantService PersistedGrantService { get; } = persistedGrantService;

    /// <inheritdoc />
    public int MediatorPriority => DefaultMediatorPriorities.High;

    /// <inheritdoc />
    public async ValueTask HandleAsync(
        OnSessionTerminatedCommand command,
        CancellationToken cancellationToken
    )
    {
        var (openIdContext, termination) = command;

        // Session-scoped when a sid is present (leaving the subject's other sessions intact); otherwise subject-wide.
        GrantFilter filter;
        if (!string.IsNullOrEmpty(termination.SessionId))
        {
            filter = new GrantFilter { SessionId = termination.SessionId };
        }
        else if (!string.IsNullOrEmpty(termination.SubjectId))
        {
            filter = new GrantFilter { SubjectId = termination.SubjectId };
        }
        else
        {
            return;
        }

        var revokedWhen = TimeProvider.GetUtcNowWithPrecisionInSeconds();

        await PersistedGrantService.RevokeWhereAsync(
            openIdContext,
            filter,
            revokedWhen,
            cancellationToken
        );
    }
}
