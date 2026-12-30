using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Rounding;
using Fdw.Services.Calculations.Abstractions.Trees;

namespace Fdw.Services.Calculations.Abstractions.CalculationNodeOptions;

/// <summary>
/// Rounds a number to a stated number of decimal places in a stated midpoint mode. The mode has no default: it is the name of
/// an option of <see cref="RoundingModes"/> (ToEven, AwayFromZero, ToZero, ToNegativeInfinity or ToPositiveInfinity).
/// </summary>
[TypeOption(typeof(CalculationNodeTypes), "Round", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RoundNode : CalculationNodeBase
{
    private const int MaxPlaces = 28;

    private static readonly MethodInfo Method = typeof(Math).GetMethod(nameof(Math.Round), new[] { typeof(decimal), typeof(int), typeof(MidpointRounding) })
        ?? throw new InvalidOperationException("Math.Round(decimal, int, MidpointRounding) was not found");

    /// <summary>
    /// Initializes a new instance of the <see cref="RoundNode"/> class.
    /// </summary>
    public RoundNode()
        : base("Round", "Rounds a number to a stated number of decimal places in a stated midpoint mode.", 1, 1)
    {
    }

    /// <inheritdoc />
    public override IReadOnlyList<string> Members { get; } = new[] { "places", "mode" };

    /// <inheritdoc />
    public override IReadOnlyList<string> Modes => ModeNames();

    /// <inheritdoc />
    [ReturnsResultCodes(22012)]
    public override Result Check(CalculationNode node, ICalculationScope scope)
    {
        if (node.Places is not { } places || places < 0 || places > MaxPlaces)
        {
            return Invalid(node, scope, $"a Round needs places from 0 to {MaxPlaces}");
        }

        return node.Mode is { } mode && !ReferenceEquals(RoundingModes.ByName(mode), RoundingModes.NotFound)
            ? Result.Succeeded()
            : Invalid(node, scope, $"a Round needs a mode, one of {string.Join(", ", ModeNames())}");
    }

    /// <inheritdoc />
    public override Expression Emit(NodeEmission emission)
    {
        if (emission.Node.Places is not { } places || emission.Node.Mode is not { } modeName
            || RoundingModes.ByName(modeName) is not { } mode || ReferenceEquals(mode, RoundingModes.NotFound))
        {
            throw new InvalidOperationException("A Round node without places or a known mode reached Emit; Check refuses it");
        }

        return Expression.Call(Method, emission.Operands[0], Expression.Constant(places), Expression.Constant(mode.Midpoint));
    }

    private static List<string> ModeNames() => RoundingModes.All().Select(mode => mode.Name).ToList();
}
