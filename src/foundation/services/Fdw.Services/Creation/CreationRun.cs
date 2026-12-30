using Fdw.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Creation.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Creation;

/// <summary>
/// The one way a thing is created with what belongs to it: its own record first, then each part its request names, all of them or none.
/// </summary>
/// <remarks>
/// The writes have no transaction across them, because the parts are in different domains and may be in different stores. So once the record is written the creation no longer
/// listens to the caller's token, and a failure removes what was made, newest first (FDW-5271, FDW-8710). A removal that fails is logged as critical, does not stop the next
/// one, and is stated in the answer: something was left, and sending the request again would be refused.
/// </remarks>
public static class CreationRun
{
    /// <summary>Says whether every part a request names can be made: the host has a maker for it, and the maker allows it. Nothing is written.</summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="request">What is to be made.</param>
    /// <param name="name">What the thing is called in a log line and a refusal, such as <c>organization 'legal'</c>.</param>
    /// <param name="makers">Every maker of a part of this request the host has.</param>
    /// <param name="logger">The logger of the domain that creates the thing.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Success, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Check<TRequest, TOwner>(
        TRequest request, string name, IEnumerable<ICreatedWith<TRequest>> makers, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
        where TRequest : ICreationRequest
    {
        var parts = Asked(request, name, makers, logger);
        return !parts.HasSucceeded(out var partsValue) || partsValue is not { } asked
            ? parts.PassUp()
            : await CheckEach(request, asked, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates a thing: the parts are found and checked, the record is written, then the parts are made.</summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="request">What is to be made.</param>
    /// <param name="createdId">The id the thing is made with.</param>
    /// <param name="name">What the thing is called in a log line and a refusal.</param>
    /// <param name="makers">Every maker of a part of this request the host has.</param>
    /// <param name="write">Writes the thing's own record. A write that fails leaves nothing.</param>
    /// <param name="remove">Removes the thing's own record.</param>
    /// <param name="logger">The logger of the domain that creates the thing.</param>
    /// <param name="cancellationToken">Cancels the creation until the record is written.</param>
    /// <returns>The id; or the refusal or failure, with nothing left behind unless it says so.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<Guid>> Run<TRequest, TOwner>(
        TRequest request,
        Guid createdId,
        string name,
        IEnumerable<ICreatedWith<TRequest>> makers,
        Func<CancellationToken, Task<Result>> write,
        Func<CancellationToken, Task<Result>> remove,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
        where TRequest : ICreationRequest
    {
        var parts = Asked(request, name, makers, logger);
        if (!parts.HasSucceeded(out var partsValue) || partsValue is not { } asked) return parts.PassUp<Guid>();

        var allowed = await CheckEach(request, asked, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess) return allowed.PassUp<Guid>();

        // The last point a dropped request stops the creation: nothing is made yet.
        if (cancellationToken.IsCancellationRequested) return Cancelled.From(CreationLog<TOwner>.NotStarted(logger, name));

        var written = await write(CancellationToken.None).ConfigureAwait(false);
        if (!written.IsSuccess) return written.PassUp<Guid>();

        for (var at = 0; at < asked.Count; at++)
        {
            var made = await asked[at].Make(request, createdId, CancellationToken.None).ConfigureAwait(false);
            if (made.IsSuccess) continue;

            CreationLog<TOwner>.Undoing(logger, name, asked[at].Part, made.CurrentMessage);
            var left = await Undo(request, createdId, name, asked.Take(at + 1).Reverse(), remove, logger).ConfigureAwait(false);
            if (left is null) return made.PassUp<Guid>();

            // A cancelled part whose undo left something behind answers what was left, never the cancel (FDW-6830).
            return made.IsCancelled
                ? Failure.From(left)
                : made.Caused(left).PassUp<Guid>();
        }

        CreationLog<TOwner>.Created(logger, name, createdId, asked.Count);
        return Result<Guid>.Succeeded(createdId);
    }

    /// <summary>Removes a thing that was just created, when what it was created for failed: its parts, newest first, then its record.</summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="request">What was made.</param>
    /// <param name="createdId">The id it was made with.</param>
    /// <param name="name">What the thing is called in a log line and a refusal.</param>
    /// <param name="makers">Every maker of a part of this request the host has.</param>
    /// <param name="remove">Removes the thing's own record.</param>
    /// <param name="logger">The logger of the domain that creates the thing.</param>
    /// <returns>Success; or a failure that names what was left. It takes no token: a removal that stopped part way would leave something half made.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [RunsToCompletion("Removes what a creation left behind; stopping halfway leaves it half made")]
    public static async Task<Result> Remove<TRequest, TOwner>(
        TRequest request,
        Guid createdId,
        string name,
        IEnumerable<ICreatedWith<TRequest>> makers,
        Func<CancellationToken, Task<Result>> remove,
        ILogger<TOwner> logger)
        where TRequest : ICreationRequest
    {
        var parts = Asked(request, name, makers, logger);
        if (!parts.HasSucceeded(out var partsValue) || partsValue is not { } asked) return parts.PassUp();

        var left = await Undo(request, createdId, name, Enumerable.Reverse(asked), remove, logger).ConfigureAwait(false);
        return left is null ? Result.Succeeded() : Failure.From(left);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> CheckEach<TRequest>(TRequest request, List<ICreatedWith<TRequest>> asked, CancellationToken cancellationToken)
        where TRequest : ICreationRequest
    {
        foreach (var part in asked)
        {
            var allowed = await part.Check(request, cancellationToken).ConfigureAwait(false);
            if (!allowed.IsSuccess) return allowed;
        }

        return Result.Succeeded();
    }

    // The makers of the parts the request names, in their order. A part nothing makes is refused: the host lacks the package that owns it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<List<ICreatedWith<TRequest>>> Asked<TRequest, TOwner>(
        TRequest request, string name, IEnumerable<ICreatedWith<TRequest>> makers, ILogger<TOwner> logger)
        where TRequest : ICreationRequest
    {
        var known = makers.ToList();
        var asked = new List<ICreatedWith<TRequest>>();
        foreach (var part in request.Parts)
        {
            var maker = known.Find(candidate => string.Equals(candidate.Part, part, StringComparison.Ordinal));
            if (maker is null) return Failure.From(CreationLog<TOwner>.PartNotAvailable(logger, name, part));
            asked.Add(maker);
        }

        return Result<List<ICreatedWith<TRequest>>>.Succeeded([.. asked.OrderBy(maker => maker.Order)]);
    }

    // Removes the parts in the order given, then the record. Each removal that fails or is cancelled is logged and does not stop the next.
    // Answers the message of what was left, or null when nothing was: a cancelled removal left its part, so an undo is never a cancel.
    [RunsToCompletion("Removes what a creation left behind; stopping halfway leaves it half made")]
    private static async Task<IGenericMessage?> Undo<TRequest, TOwner>(
        TRequest request, Guid createdId, string name, IEnumerable<ICreatedWith<TRequest>> made, Func<CancellationToken, Task<Result>> remove, ILogger<TOwner> logger)
        where TRequest : ICreationRequest
    {
        var left = new List<string>();
        foreach (var part in made)
            Note(await part.Remove(request, createdId, CancellationToken.None).ConfigureAwait(false), part.Part);

        Note(await remove(CancellationToken.None).ConfigureAwait(false), "its record");
        return left.Count == 0
            ? null
            : CreationLog<TOwner>.LeftHalfMade(logger, name, string.Join(", ", left));

        void Note(Result removed, string what)
        {
            if (removed.IsSuccess) return;
            CreationLog<TOwner>.NotRemoved(logger, name, what, removed.CurrentMessage);
            left.Add(what);
        }
    }
}
