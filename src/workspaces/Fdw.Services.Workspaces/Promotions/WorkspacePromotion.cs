using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Moves a set of items between two workspaces: judged whole, written in one unit, recorded under the target (FDW-8982).</summary>
/// <remarks>
/// <para>
/// The two workspaces are read and the caller's right to write each is asked of <see cref="IWorkspaceAccessPolicy"/>, whose refusal is passed up as it is. Then
/// every <see cref="PromotionRefusalBase"/> judges the whole set, and every refusal found is listed in one answer; a set with any refusal writes nothing. A set
/// that passes is written inside <see cref="IWorkspaceOwnedItemGate.Release"/>, so the decision of who may release an item whose release is decided is asked
/// before anything is changed, and in one unit: the target workspace's save, which writes the record of each item under it, then for each item the retire of the
/// source's <c>Owns</c> row (checked to be exactly one row) and the move its kind's package writes.
/// </para>
/// <para>
/// No kind is named here: what an item may do is asked of its kind, and how it moves is the mover its package registered.
/// </para>
/// </remarks>
public sealed class WorkspacePromotion : IWorkspacePromotion
{
    private const string PromotionContainer = "WorkspacePromotion";

    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IWorkspaceOwnedItemGate _gate;
    private readonly IWorkspaceResourceMovers _movers;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly IWorkspacePromotionRecords _records;
    private readonly IServiceProvider _services;
    private readonly PromotionOwnsClaim _claim;
    private readonly ILogger<WorkspacePromotion> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspacePromotion"/> class.</summary>
    /// <param name="workspaces">Reads the two workspaces and writes the target with the unit of the move.</param>
    /// <param name="access">Decides whether the caller may write each workspace.</param>
    /// <param name="gate">The decision of who may release an owned item whose release is decided.</param>
    /// <param name="movers">Finds the mover of a kind.</param>
    /// <param name="authentication">The caller, recorded as the one who promoted.</param>
    /// <param name="records">Reads the records of promotions.</param>
    /// <param name="services">Lets a refusal reach a service this package does not know, as it judges.</param>
    /// <param name="dataStoreName">The configuration connection the workspace rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="logger">The logger.</param>
    public WorkspacePromotion(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IWorkspaceOwnedItemGate gate,
        IWorkspaceResourceMovers movers,
        IAuthenticationContextAccessor authentication,
        IWorkspacePromotionRecords records,
        IServiceProvider services,
        string dataStoreName,
        string pathName,
        ILogger<WorkspacePromotion>? logger = null)
    {
        _workspaces = workspaces;
        _access = access;
        _gate = gate;
        _movers = movers;
        _authentication = authentication;
        _records = records;
        _services = services;
        _logger = logger ?? NullLogger<WorkspacePromotion>.Instance;
        _claim = new PromotionOwnsClaim(dataStoreName, pathName, _logger);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Promote(
        string sourceName, PromotionRequest request, CancellationToken cancellationToken = default)
    {
        var asked = Items(sourceName, request);
        if (!asked.HasSucceeded(out var askedValue) || askedValue is not { } items)
            return asked.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        var source = await Writable(sourceName, cancellationToken).ConfigureAwait(false);
        if (!source.HasSucceeded(out var sourceValue) || sourceValue is not { } sourceWorkspace)
            return source.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        var targeted = await Writable(request.Target, cancellationToken).ConfigureAwait(false);
        if (!targeted.HasSucceeded(out var targetedValue) || targetedValue is not { } targetWorkspace)
            return targeted.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        var allowed = await MayMove(sourceWorkspace, targetWorkspace, items, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
            return allowed.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        WorkspacePromotionLog<WorkspacePromotion>.Judging(_logger, sourceWorkspace.Name, targetWorkspace.Name, items.Count);
        var judgement = new PromotionJudgement(sourceWorkspace, targetWorkspace, items, _movers, _logger, _services);
        var refused = await Refusals(judgement, cancellationToken).ConfigureAwait(false);
        if (!refused.HasSucceeded(out var refusedValue) || refusedValue is not { } refusals)
            return refused.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        if (refusals.Count > 0)
        {
            WorkspacePromotionLog<WorkspacePromotion>.Refused(_logger, sourceWorkspace.Name, targetWorkspace.Name, refusals.Count);
            return Failure.Combine(refusals);
        }

        var prepared = await judgement.Prepared(cancellationToken).ConfigureAwait(false);
        if (!prepared.HasSucceeded(out var preparedValue) || preparedValue is not { } moves)
            return prepared.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        // Ordered before the unit opens: a set with no write order is a refusal of the request, so nothing may be written for it (FDW-8983).
        var ordered = PromotionOrder.ByReach(moves, sourceWorkspace.Name, _logger);
        if (!ordered.HasSucceeded(out var orderedValue) || orderedValue is not { } inOrder)
            return ordered.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        return await Write(judgement, moves, inOrder, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PromotionListing>> List(string workspaceName, CancellationToken cancellationToken = default)
    {
        var found = await _workspaces.Get(workspaceName, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<PromotionListing>();

        if (foundValue is not { } workspace)
            return WorkspaceAccessRefusals.Absent<PromotionListing>(workspaceName, _logger);

        var readable = await _access.MayView(workspace, cancellationToken).ConfigureAwait(false);
        if (!readable.IsSuccess)
            return readable.PassUp<PromotionListing>();

        var arrived = await _records.Into(workspace.Id, cancellationToken).ConfigureAwait(false);
        if (!arrived.HasSucceeded(out var arrivedValue) || arrivedValue is not { } arrivedRows)
            return arrived.PassUp<PromotionListing>();

        var left = await _records.From(workspace.Id, cancellationToken).ConfigureAwait(false);
        if (!left.HasSucceeded(out var leftValue) || leftValue is not { } leftRows)
            return left.PassUp<PromotionListing>();

        WorkspacePromotionLog<WorkspacePromotion>.Listed(_logger, workspace.Name, arrivedRows.Count, leftRows.Count);
        return Result<PromotionListing>.Succeeded(new PromotionListing(arrivedRows, leftRows));
    }

    // The request's items, each of a registered kind and each stated once; a request that names no target or no item is refused.
    [ReturnsResultCodes(20006, 20023)]
    private Result<IReadOnlyList<PromotionItem>> Items(string sourceName, PromotionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Target))
            return Invalid(sourceName, "it states no target workspace");

        if (request.Items.Count == 0)
            return Invalid(sourceName, "it states no item to promote");

        List<PromotionItem> items = [];
        foreach (var asked in request.Items)
        {
            var kind = WorkspaceItemTypes.ByName(asked.Kind);
            if (ReferenceEquals(kind, WorkspaceItemTypes.NotFound))
            {
                return Failure.From(
                    WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), _logger,
                    ResultDetails.Create(
                        "name", sourceName,
                        "value", asked.Kind,
                        "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(known => known.Name).OrderBy(name => name, StringComparer.Ordinal))));
            }

            if (items.Any(item => ReferenceEquals(item.Kind, kind) && item.Id == asked.Id))
                return Invalid(sourceName, $"it states the {kind.Name} {asked.Id:D} twice");

            items.Add(new PromotionItem(kind, asked.Id));
        }

        return Result<IReadOnlyList<PromotionItem>>.Succeeded(items);
    }

    [ReturnsResultCodes(20023)]
    private Result<IReadOnlyList<PromotionItem>> Invalid(string sourceName, string reason) =>
        Failure.From(
            WorkspacesResultCodes.ByName("PromotionRequestInvalid"), _logger, ResultDetails.Create("name", sourceName, "reason", reason));

    // A workspace the caller may write: the policy's own refusal, a 404 when the caller cannot see it and a 403 once they can, is passed up as it is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IWorkspaceImplementationConfiguration>> Writable(string name, CancellationToken cancellationToken)
    {
        var found = await _workspaces.Get(name, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<IWorkspaceImplementationConfiguration>();

        if (foundValue is not { } workspace)
            return WorkspaceAccessRefusals.Absent<IWorkspaceImplementationConfiguration>(name, _logger);

        var permitted = await _access.MayWrite(workspace, cancellationToken).ConfigureAwait(false);
        return !permitted.IsSuccess
            ? permitted.PassUp<IWorkspaceImplementationConfiguration>()
            : Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace);
    }

    // A promotion takes each item out of the source and puts it in the target: the caller may do both with items of its type, and the target holds them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayMove(
        IWorkspaceImplementationConfiguration source, IWorkspaceImplementationConfiguration target, IReadOnlyList<PromotionItem> items,
        CancellationToken cancellationToken)
    {
        foreach (var kind in items.Select(item => item.Kind).Distinct())
        {
            var held = WorkspaceItemAllowance.Check(target, kind, _logger);
            if (!held.IsSuccess) return held;

            var taken = await _access.MayManageItems(source, kind.Name, cancellationToken).ConfigureAwait(false);
            if (!taken.IsSuccess) return taken;

            var put = await _access.MayAddItems(target, kind.Name, cancellationToken).ConfigureAwait(false);
            if (!put.IsSuccess) return put;
        }

        return Result.Succeeded();
    }

    // Every refusal judges the whole set, in order; what each finds is gathered. A refusal that cannot read what it judges fails the judgement as it is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<Result>>> Refusals(PromotionJudgement judgement, CancellationToken cancellationToken)
    {
        List<Result> refusals = [];
        foreach (var refusal in PromotionRefusals.All().OrderBy(option => option.Order))
        {
            var judged = await refusal.Judge(judgement, cancellationToken).ConfigureAwait(false);
            if (!judged.HasSucceeded(out var judgedValue) || judgedValue is not { } found)
                return judged;

            refusals.AddRange(found);
        }

        return Result<IReadOnlyList<Result>>.Succeeded(refusals);
    }

    // The set passed every refusal: one record for each item is added to the target, in the order the request named them, and everything is written in one unit, behind
    // the owner gate, in write order.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Write(
        PromotionJudgement judgement, IReadOnlyList<PreparedPromotionItem> moves, IReadOnlyList<PreparedPromotionItem> inOrder, CancellationToken cancellationToken)
    {
        if (_authentication.Current is not { } caller || !Guid.TryParse(caller.UserId, out var userId))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOwnerUnresolved"), _logger,
                ResultDetails.Create("name", judgement.Source.Name, "reason", "the caller could not be resolved"));
        }

        var promotedAt = DateTimeOffset.UtcNow;
        List<WorkspacePromotionConfiguration> records = [.. moves.Select(move => new WorkspacePromotionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = move.Move.Label,
            FromWorkspaceId = judgement.Source.Id,
            ResourceType = move.Item.Kind.Name,
            ResourceId = move.Item.Id,
            PromotedByUserId = userId,
            PromotedAt = promotedAt,
            // Stamped here as the attach endpoint stamps it: the insert writes every mapped column, so an unset value would overwrite the column default (FDW-793).
            CreateDate = promotedAt,
        })];
        foreach (var record in records)
            judgement.Target.Promotions.Add(record);

        IReadOnlyList<WorkspaceResourceConfiguration> released = [.. moves.Select(move => judgement.OwnsRow(move.Item)).OfType<WorkspaceResourceConfiguration>()];
        var written = await _gate.Release(
            judgement.Source, released,
            token => _workspaces.UpdateAlongside(
                judgement.Target, judgement.Target.Domain, judgement.Target.Implementation, judgement.Target.Name,
                (unit, inner) => MoveAll(judgement, inOrder, unit, inner), token),
            cancellationToken).ConfigureAwait(false);
        if (!written.IsSuccess)
            return written.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        WorkspacePromotionLog<WorkspacePromotion>.Promoted(_logger, judgement.Source.Name, judgement.Target.Name, records.Count);
        return Result<IReadOnlyList<WorkspacePromotionRecord>>.Succeeded([.. records.Select(record => new WorkspacePromotionRecord(
            record.Id, record.Name, record.FromWorkspaceId, judgement.Target.Id, record.ResourceType, record.ResourceId, record.PromotedByUserId, record.PromotedAt))]);
    }

    // Each item in turn, in write order (an item the set carries before the item that reaches it): the source's owning row is retired, checked to be the one row, then the
    // item's own mover writes what its kind needs.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MoveAll(
        PromotionJudgement judgement, IReadOnlyList<PreparedPromotionItem> inOrder, ConfigurationWriteScope unit, CancellationToken cancellationToken)
    {
        foreach (var move in inOrder)
        {
            WorkspacePromotionLog<WorkspacePromotion>.Moving(_logger, move.Item.Kind.Name, move.Move.Label, judgement.Target.Name);
            var claimed = await _claim.Retire(unit, judgement.Source, move, cancellationToken).ConfigureAwait(false);
            if (!claimed.IsSuccess)
                return claimed;

            var moved = await move.Move.Move(unit, cancellationToken).ConfigureAwait(false);
            if (!moved.IsSuccess)
                return moved;

        }

        return Result.Succeeded();
    }
}
