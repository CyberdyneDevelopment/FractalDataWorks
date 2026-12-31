using System;
using Fdw.MessageLogging;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// Builds the evaluators of Date evaluations (FDW-9500). The zone and the granularity are found once, here: a stored row whose zone the server does not know, or whose
/// granularity is no option, is refused, never given a stand-in.
/// </summary>
public sealed class DateEvaluatorFactory : EvaluatorFactoryBase<DateEvaluator, DateEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DateEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public DateEvaluatorFactory(ILogger<DateEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<DateEvaluator> Create(DateEvaluationConfiguration configuration)
    {
        var zone = DateEvaluationChecks.Zone(configuration.Name, configuration.TimeZone, Logger);
        if (!zone.HasSucceeded(out _))
        {
            return zone.PassUp<DateEvaluator>();
        }

        var granularity = DateGranularities.ByName(configuration.Granularity);
        return ReferenceEquals(granularity, DateGranularities.NotFound)
            ? Failure.From(
                OperationsResultCodes.ByName("EvaluationConfigurationInvalid"),
                Logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("EvaluationType", "Date").With("Member", nameof(DateEvaluationConfiguration.Granularity))
                    .With("Reason", $"is '{configuration.Granularity}', which is no granularity"))
            : base.Create(configuration);
    }

    /// <inheritdoc/>
    protected override DateEvaluator Build(DateEvaluationConfiguration configuration)
        => new(configuration, TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZone), DateGranularities.ByName(configuration.Granularity), Logger.ForOwner<DateEvaluator>());
}
