using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Buffering;

namespace Fdw.Services.Authentication.Abstractions.SignIns;

/// <summary>
/// The log of who signed in and when (FDW-2729): one row for every sign-in, kept in AuthDb apart from the user's configuration,
/// because a sign-in is an observation and not a change to who the person is.
/// </summary>
/// <remarks>
/// <para>
/// A refused or suspended sign-in is not recorded. An API key or a personal access token is recorded on every request it authenticates. Each
/// row also carries who was calling (<see cref="ISignInCaller"/>), read from the request in hand through <see cref="Caller"/> when the sign-in is made.
/// </para>
/// <para>
/// A sign-in only records, so the log is <see cref="BufferedAttribute"/> (FDW-9639): a sign-in is queued on the generated <c>BufferedSignInLog</c>, a writer of
/// the host (<see cref="BufferScopes.Host"/>), and written after the request has gone on; the host's stop drains it. The reads and <see cref="Caller"/> answer
/// their caller, so they are <see cref="InlineAttribute"/>.
/// </para>
/// </remarks>
[Buffered]
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ISignInLog
{
    /// <summary>Records that a person signed in; a row that cannot be written is logged by the log itself, and the sign-in stands.</summary>
    /// <param name="entry">The sign-in, with who was calling.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the sign-in is queued.</returns>
    Task Record(SignInEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Describes who is calling now, read from the request in hand, for the sign-in the caller records.</summary>
    /// <returns>The caller; <see cref="SignInCaller.NotKnown"/> when there is no request.</returns>
    [Inline]
    SignInCaller Caller();

    /// <summary>Reads when each of the given people last signed in.</summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The time of each person's latest sign-in. A person who has never signed in is absent from the result, which is the state
    /// "never signed in" and not a missing answer.
    /// </returns>
    [Inline]
    Task<Result<IReadOnlyDictionary<Guid, DateTimeOffset>>> LastSignIns(IReadOnlyList<Guid> userIds, CancellationToken cancellationToken = default);

    /// <summary>Reads a page of one person's sign-ins, newest first.</summary>
    /// <param name="userId">The person.</param>
    /// <param name="skip">How many of the newest sign-ins precede the page.</param>
    /// <param name="take">How many sign-ins the page holds at most.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page, newest first; empty when the person has never signed in or the page is past the last one.</returns>
    [Inline]
    Task<Result<IReadOnlyList<SignInRecord>>> SignIns(Guid userId, int skip, int take, CancellationToken cancellationToken = default);
}
