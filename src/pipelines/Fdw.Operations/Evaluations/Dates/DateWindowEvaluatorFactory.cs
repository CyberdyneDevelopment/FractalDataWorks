using System;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// Builds the evaluators of DateWindow evaluations (FDW-9500). The zone and the kind are found once, here, and the window is checked against its kind: a stored row the
/// server cannot read as a window is refused, never given a stand-in.
/// </summary>
public sealed class DateWindowEvaluatorFactory : EvaluatorFactoryBase<DateWindowEvaluator, DateWindowEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DateWindowEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public DateWindowEvaluatorFactory(ILogger<DateWindowEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<DateWindowEvaluator> Create(DateWindowEvaluationConfiguration configuration)
    {
        var zone = DateEvaluationChecks.Zone(configuration.Name, configuration.TimeZone, Logger);
        if (!zone.HasSucceeded(out _))
        {
            return zone.PassUp<DateWindowEvaluator>();
        }

        var kind = DateEvaluationChecks.Kind(configuration, Logger);
        if (!kind.HasSucceeded(out var kindValue) || kindValue is not { } shape)
        {
            return kind.PassUp<DateWindowEvaluator>();
        }

        var checkedShape = DateEvaluationChecks.Shape(configuration, shape, Logger);
        return !checkedShape.IsSuccess ? checkedShape.PassUp<DateWindowEvaluator>() : base.Create(configuration);
    }

    /// <inheritdoc/>
    protected override DateWindowEvaluator Build(DateWindowEvaluationConfiguration configuration)
        => new(configuration, TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZone), DateWindowKinds.ByName(configuration.WindowKind), Logger.ForOwner<DateWindowEvaluator>());
}
