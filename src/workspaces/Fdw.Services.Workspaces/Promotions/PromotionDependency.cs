using System;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Something a promoted item reads, which a workspace may own (FDW-8982).</summary>
/// <param name="Kind">The kind of what is read.</param>
/// <param name="Id">Its Id.</param>
/// <param name="Label">Its name, for the refusal that lists it.</param>
public sealed record PromotionDependency(IWorkspaceResourceKind Kind, Guid Id, string Label);
