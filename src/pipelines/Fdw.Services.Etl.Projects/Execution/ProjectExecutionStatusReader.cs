using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Execution;

/// <summary>
/// Reads and assembles the rollup execution status tree for a project execution.
/// Walks <see cref="IExecutionTracker.GetChildren"/> recursively to build the full hierarchy.
/// </summary>
public sealed class ProjectExecutionStatusReader : IProjectExecutionStatusReader
{
    private readonly IExecutionTracker _tracker;
    private readonly ILogger<ProjectExecutionStatusReader> _logger;

    private static readonly HashSet<string> TerminalStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "Completed", "Failed", "Cancelled", "Interrupted", "TimedOut"
    };

    private static readonly HashSet<string> FailureStates = new HashSet<string>(StringComparer.Ordinal)
    {
        "Failed"
    };

    /// <summary>Initializes a new instance of <see cref="ProjectExecutionStatusReader"/>.</summary>
    public ProjectExecutionStatusReader(
        IExecutionTracker tracker,
        ILogger<ProjectExecutionStatusReader>? logger = null)
    {
        _tracker = tracker;
        _logger = logger ?? NullLogger<ProjectExecutionStatusReader>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ProjectExecutionStatusNode>> GetStatusTree(
        Guid projectExecutionItemId,
        CancellationToken cancellationToken = default)
    {
        var itemResult = await _tracker.GetItem(projectExecutionItemId, cancellationToken).ConfigureAwait(false);
        if (itemResult.IsCancelled)
        {
            return itemResult.PassUp<ProjectExecutionStatusNode>();
        }

        if (!itemResult.HasSucceeded(out var item) || item is null)
        {
            if (itemResult.Messages.Count > 0)
            {
                return itemResult.PassUp<ProjectExecutionStatusNode>();
            }

            var notFoundMessage = ProjectOrchestratorLog<ProjectExecutionStatusReader>.ProjectExecutionItemNotFound(
                _logger, projectExecutionItemId);
            return Failure.From(notFoundMessage);
        }

        return await BuildNode(item, depth: 0, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ProjectExecutionStatusNode>> BuildNode(
        IExecutionItem item,
        int depth,
        CancellationToken cancellationToken)
    {
        var node = new ProjectExecutionStatusNode
        {
            ExecutionItem = item,
            Depth = depth,
            RollupState = item.State.Name
        };

        var childrenResult = await _tracker.GetChildren(item.Id, cancellationToken).ConfigureAwait(false);
        if (!childrenResult.HasSucceeded(out var children))
        {
            return childrenResult.PassUp<ProjectExecutionStatusNode>();
        }

        foreach (var child in children ?? [])
        {
            var childNode = await BuildNode(child, depth + 1, cancellationToken).ConfigureAwait(false);
            if (!childNode.HasSucceeded(out var built) || built is null)
            {
                return childNode;
            }

            node.Children.Add(built);
        }

        if (node.Children.Count > 0)
        {
            node.RollupState = ComputeRollupState(node.Children);
        }

        return Result<ProjectExecutionStatusNode>.Succeeded(node);
    }

    /// <summary>
    /// Computes the rollup state for a parent node from its children's rollup states.
    /// Severity hierarchy: Failed > Running > Completed > Cancelled > Unknown.
    /// </summary>
    private static string ComputeRollupState(IList<ProjectExecutionStatusNode> children)
    {
        var hasRunning = false;
        var hasFailed = false;
        var allTerminal = true;

        foreach (var child in children)
        {
            var state = child.RollupState;
            if (FailureStates.Contains(state))
            {
                hasFailed = true;
            }
            else if (string.Equals(state, "Running", StringComparison.Ordinal))
            {
                hasRunning = true;
            }

            if (!TerminalStates.Contains(state))
            {
                allTerminal = false;
            }
        }

        if (hasFailed)
        {
            return "Failed";
        }

        if (hasRunning)
        {
            return "Running";
        }

        if (allTerminal)
        {
            return "Completed";
        }

        return "Initialized";
    }
}
