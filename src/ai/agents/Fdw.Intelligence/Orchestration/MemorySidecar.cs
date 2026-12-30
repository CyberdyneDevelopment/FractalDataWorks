using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Intelligence.Logging;
using Fdw.Intelligence.Memory;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Intelligence.Orchestration;

/// <summary>
/// Background worker that monitors agent state and provides semantic recall triggers.
/// Implements the "Deja Vu" pattern from the Mnemosyne architecture.
/// </summary>
public sealed class MemorySidecar
{
    private static readonly string[] Triggers = new[]
    {
        "deja vu",
        "tip of my tongue",
        "missing context",
        "remember something like this"
    };

    private readonly IVectorMemoryStore _memoryStore;
    private readonly ILogger<MemorySidecar> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MemorySidecar"/> class.
    /// </summary>
    /// <param name="memoryStore">The vector memory store.</param>
    /// <param name="logger">The logger instance.</param>
    public MemorySidecar(IVectorMemoryStore memoryStore, ILogger<MemorySidecar>? logger = null)
    {
        _memoryStore = memoryStore;
        _logger = logger ?? NullLogger<MemorySidecar>.Instance;
    }

    /// <summary>
    /// Processes a stream of terminal output and looks for recall triggers.
    /// When a trigger phrase is detected, queries the memory store for related context.
    /// </summary>
    /// <param name="streamContent">The content to evaluate.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// A success holding the recalled context; a None when no trigger is found or nothing is recalled; the store's failure or cancel, passed up.
    /// </returns>
    [ReturnsResultCodes]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Evaluate(string streamContent, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(streamContent))
        {
            return Result<string>.NoValue();
        }

        if (!Triggers.Any(t => streamContent.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            return Result<string>.NoValue();
        }

        IntelligenceLog<MemorySidecar>.TriggerDetected(_logger, streamContent);

        var query = ExtractQuery(streamContent);
        var memoriesResult = await _memoryStore.Recall(query, 3, cancellationToken: ct).ConfigureAwait(false);
        if (!memoriesResult.HasSucceeded(out var memories))
            return memoriesResult.PassUp<string>();

        if (memories is not { Count: > 0 })
        {
            return Result<string>.NoValue();
        }

        var response = "[SYSTEM RECALL]: Based on your thought, I found these related items in your project memory:\n" +
                       string.Join("\n---\n", memories.Select(m => m.Content));

        IntelligenceLog<MemorySidecar>.RecallInjected(_logger, memories.Count);
        return Result<string>.Succeeded(response);
    }

    private static string ExtractQuery(string streamContent)
    {
        var words = streamContent.Split(' ');
        return words.Length > 0 ? words[words.Length - 1] : streamContent;
    }
}
