using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>What every refusal of a promotion judges: the two workspaces, the items, and what the movers read about them (FDW-8982).</summary>
/// <remarks>
/// One judgement is made of a whole set before any write. The movers are asked once, for the items that are of a promotable kind and that the source owns, and each
/// refusal reads the answer, so adding a refusal is one class and asks the movers nothing again.
/// </remarks>
public sealed class PromotionJudgement
{
    private readonly IWorkspaceResourceMovers _movers;
    private Result<IReadOnlyList<PreparedPromotionItem>>? _prepared;

    /// <summary>Initializes a new instance of the <see cref="PromotionJudgement"/> class.</summary>
    /// <param name="source">The workspace the items leave, as read.</param>
    /// <param name="target">The workspace they move into, as read.</param>
    /// <param name="items">The items, each of a registered kind.</param>
    /// <param name="movers">Finds the mover of a kind.</param>
    /// <param name="logger">The logger the refusals write to.</param>
    /// <param name="services">The services a refusal may ask for what only its own package knows, such as the questions a workspace has raised.</param>
    public PromotionJudgement(
        IWorkspaceImplementationConfiguration source, IWorkspaceImplementationConfiguration target, IReadOnlyList<PromotionItem> items,
        IWorkspaceResourceMovers movers, ILogger logger, IServiceProvider services)
    {
        Source = source;
        Target = target;
        Items = items;
        _movers = movers;
        Logger = logger;
        Services = services;
    }

    /// <summary>Gets the workspace the items leave.</summary>
    public IWorkspaceImplementationConfiguration Source { get; }

    /// <summary>Gets the workspace the items move into.</summary>
    public IWorkspaceImplementationConfiguration Target { get; }

    /// <summary>Gets the items.</summary>
    public IReadOnlyList<PromotionItem> Items { get; }

    /// <summary>Gets the logger the refusals write to.</summary>
    public ILogger Logger { get; }

    /// <summary>Gets the services a refusal may ask for what only its own package knows.</summary>
    public IServiceProvider Services { get; }

    /// <summary>Finds the current <c>Owns</c> row the source holds for an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The row; null when the source owns no such item.</returns>
    public WorkspaceResourceConfiguration? OwnsRow(PromotionItem item) =>
        Source.Resources.FirstOrDefault(row =>
            row.IsCurrent && !row.IsDeleted && row.ResourceId == item.Id
            && string.Equals(row.ResourceType, item.Kind.Name, StringComparison.Ordinal)
            && ReferenceEquals(WorkspaceResourceRelationships.ByName(row.Relationship), WorkspaceResourceRelationships.Owns));

    /// <summary>Reads each item that is of a promotable kind and that the source owns, through its kind's mover.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The prepared items; a failure when a kind has no mover, or when a mover cannot read what it needs, passed up as it is.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PreparedPromotionItem>>> Prepared(CancellationToken cancellationToken = default)
    {
        if (_prepared is { } done)
            return done;

        List<PreparedPromotionItem> prepared = [];
        foreach (var item in Items.Where(item => item.Kind.CanBePromoted && OwnsRow(item) is not null))
        {
            var mover = _movers.Find(item.Kind);
            if (!mover.HasSucceeded(out var moverValue) || moverValue is not { } found)
                return Remember(mover.PassUp<IReadOnlyList<PreparedPromotionItem>>());

            var move = await found.Prepare(new PromotionMoveRequest(Source, Target, item.Id), cancellationToken).ConfigureAwait(false);
            if (!move.HasSucceeded(out var moveValue) || moveValue is not { } ready)
                return Remember(move.PassUp<IReadOnlyList<PreparedPromotionItem>>());

            prepared.Add(new PreparedPromotionItem(item, ready));
        }

        return Remember(Result<IReadOnlyList<PreparedPromotionItem>>.Succeeded(prepared));
    }

    // Keeps the answer, so a second read of the prepared items answers the same without reading again.
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(answer))]
    private Result<IReadOnlyList<PreparedPromotionItem>> Remember(Result<IReadOnlyList<PreparedPromotionItem>> answer)
    {
        _prepared = answer;
        return answer;
    }
}
