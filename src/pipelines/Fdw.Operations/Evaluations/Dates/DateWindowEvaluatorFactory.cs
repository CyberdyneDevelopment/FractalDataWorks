using System;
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
    public override IGenericResult<DateWindowEvaluator> Create(DateWindowEvaluationConfiguration configuration)
    {
        var zone = DateEvaluationChecks.Zone(configuration.Name, configuration.TimeZone, Logger);
        if (zone.IsFailure)
        {
            return zone.ToNewResult<DateWindowEvaluator>();
        }

        var kind = DateEvaluationChecks.Kind(configuration, Logger);
        if (kind.IsFailure || kind.Value is not { } shape)
        {
            return kind.ToNewResult<DateWindowEvaluator>();
        }

        var checkedShape = DateEvaluationChecks.Shape(configuration, shape, Logger);
        return checkedShape.IsFailure ? checkedShape.ToNewResult<DateWindowEvaluator>() : base.Create(configuration);
    }

    /// <inheritdoc/>
    protected override DateWindowEvaluator Build(DateWindowEvaluationConfiguration configuration)
        => new(configuration, TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZone), DateWindowKinds.ByName(configuration.WindowKind), Logger);
}
