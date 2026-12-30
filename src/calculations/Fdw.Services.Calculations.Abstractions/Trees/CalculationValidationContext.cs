using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.CalculationNodeOptions;
using Fdw.Services.Calculations.Abstractions.TreeResultCodes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Trees;

/// <summary>
/// What a validation pass of one calculation array remembers: the results defined so far, the input fields read, and how
/// many nodes were seen.
/// </summary>
internal sealed class CalculationValidationContext : ICalculationScope
{
    private readonly HashSet<string> _defined = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Type> _types = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly CalculationLimits _limits;
    private int _nodes;

    public CalculationValidationContext(CalculationLimits limits, ILogger logger)
    {
        _limits = limits;
        Logger = logger;
    }

    public ILogger Logger { get; }

    public HashSet<string> Defined => _defined;

    public bool HasField(string name) => _fields.Contains(name);

    public bool IsDefined(string result) => _defined.Contains(result);

    public void Reads(string field) => _fields.Add(field);

    public Type? TypeOf(string result) => _types.TryGetValue(result, out var type) ? type : null;

    public bool Define(string result, Type type)
    {
        _types[result] = type;
        return _defined.Add(result);
    }

    // Counts a node and refuses the array when the node count or the nesting depth passes a stated limit.
    [ReturnsResultCodes(22017)]
    public Result Enter(CalculationNode node, int depth)
    {
        _nodes++;
        if (_nodes > _limits.MaxNodes)
        {
            return Exceeded(node, $"the array has more than {_limits.MaxNodes} nodes");
        }

        return depth > _limits.MaxDepth
            ? Exceeded(node, $"a tree is nested deeper than {_limits.MaxDepth}")
            : Result.Succeeded();
    }

    [ReturnsResultCodes(22017)]
    private Result Exceeded(CalculationNode node, string reason) =>
        Failure.From(CalculationTreeResultCodes.ByName("LimitExceeded"), Logger,
            ResultDetails.Create("node", node.Describe(), "reason", reason));
}
