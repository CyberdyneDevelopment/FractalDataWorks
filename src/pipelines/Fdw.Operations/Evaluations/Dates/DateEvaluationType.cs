using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// The Date evaluation type (FDW-9500): whether the moment of what is judged falls before, on or after a stated moment, both read in a stated time zone and compared at a
/// stated granularity. It judges every subject, since every subject has a moment.
/// </summary>
[Implementation(typeof(EvaluationTypes), "Date")]
public sealed class DateEvaluationType : EvaluationTypeOptionBase<IEvaluationSubject, DateEvaluator, DateEvaluatorFactory, DateEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DateEvaluationType"/> class.</summary>
    public DateEvaluationType()
        : base(
            "Date",
            "Date",
            "Whether the moment of what is judged falls before, on or after a stated moment, read in a stated time zone at a stated granularity.",
            judges: [.. EvaluationSubjects.All().Select(subject => subject.Name)],
            fields: DateEvaluator.Fields,
            configurationFields:
            [
                new EvaluationConfigurationField(nameof(DateEvaluationConfiguration.Moment), typeof(DateTimeOffset), true, "The moment the moment of what is judged is compared with.", []),
                new EvaluationConfigurationField(nameof(DateEvaluationConfiguration.TimeZone), typeof(string), true, "The time zone both moments are read in, as the server knows it (for example Europe/London).", []),
                new EvaluationConfigurationField(
                    nameof(DateEvaluationConfiguration.Granularity), typeof(string), true, "The unit the two moments are compared at.", [.. DateGranularities.All().Select(granularity => granularity.Name)]),
            ])
    {
    }

    /// <inheritdoc/>
    /// <remarks>The zone must be one the server knows (<c>TimeZoneUnknown</c>, OPS-20025) and the granularity an option (<c>EvaluationConfigurationInvalid</c>).</remarks>
    [ReturnsResultCodes(20020, 20025, 90002, 91010)]
    public override Task<Result> Check(IEvaluationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (configuration is not DateEvaluationConfiguration date)
        {
            return Task.FromResult(Refused(configuration.Name, nameof(DateEvaluationConfiguration), "is not a Date evaluation's configuration", logger));
        }

        var zone = DateEvaluationChecks.Zone(date.Name, date.TimeZone, logger);
        if (!zone.HasSucceeded(out _))
        {
            return Task.FromResult(zone.PassUp());
        }

        return Task.FromResult(DateGranularities.All().Any(granularity => string.Equals(granularity.Name, date.Granularity, StringComparison.Ordinal))
            ? Result.Succeeded()
            : Refused(date.Name, nameof(DateEvaluationConfiguration.Granularity), $"is '{date.Granularity}', which is not one of {string.Join(", ", DateGranularities.All().Select(granularity => granularity.Name))}", logger));
    }
}
