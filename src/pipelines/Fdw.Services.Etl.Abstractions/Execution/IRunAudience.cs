using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>
/// Who may follow a run besides the person it is for (FDW-6140). Sharing is the consumer's: a conversation is theirs, so a host that lets others follow it registers an audience; a host that registers none lets the
/// person alone follow.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRunAudience
{
    /// <summary>Says whether a person may follow the pieces of a run.</summary>
    /// <param name="person">The person who asks.</param>
    /// <param name="tenantId">The tenant the run ran in.</param>
    /// <param name="claimRootId">The first run of the chain the pieces belong to.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>Whether the person may follow; or the failure that says the audience could not be read, which refuses nobody on its own and is never taken for a yes.</returns>
    Task<Result<bool>> MayFollow(Guid person, Guid tenantId, Guid claimRootId, CancellationToken cancellationToken = default);

    /// <summary>Says who is given the next piece of a run as it is written, besides the person the run is for.</summary>
    /// <remarks>
    /// It is asked for each piece, by the host that writes it, so somebody taken out of the audience gets no further piece on any host. Answer it from memory where that can be done. It names only people
    /// <see cref="MayFollow"/> says yes to, and may leave out those who do not have the run open: they read the stream when they open it.
    /// </remarks>
    /// <param name="tenantId">The tenant the run runs in.</param>
    /// <param name="claimRootId">The first run of the chain the piece belongs to.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>The people, or nobody for a host that shows a run only when it is opened; or the failure that says the audience could not be read, and then the piece goes to the run's person alone.</returns>
    Task<Result<IReadOnlyCollection<Guid>>> Followers(Guid tenantId, Guid claimRootId, CancellationToken cancellationToken = default);
}
