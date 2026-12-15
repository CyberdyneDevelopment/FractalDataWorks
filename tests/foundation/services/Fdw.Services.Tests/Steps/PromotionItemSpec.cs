using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;

namespace Fdw.Services.Tests.Steps;

/// <summary>What a promotion scenario states about one item: what it is, what its mover reads, and what its mover refuses or fails (FDW-8982).</summary>
/// <param name="Name">The label the item's mover answers.</param>
/// <param name="Kind">The kind of the item.</param>
/// <param name="Id">The item's id; a move keeps it.</param>
internal sealed record PromotionItemSpec(string Name, IWorkspaceResourceKind Kind, Guid Id)
{
    /// <summary>Gets what a read through the item reaches, as its mover answers it.</summary>
    public List<PromotionDependency> Reaches { get; } = [];

    /// <summary>Gets the refusals the item's mover makes of its own move.</summary>
    public List<IGenericResult> Refusals { get; } = [];

    /// <summary>Gets or sets the failure the item's mover answers when its write fails; none when it writes.</summary>
    public IGenericResult? MoveFailure { get; set; }
}
