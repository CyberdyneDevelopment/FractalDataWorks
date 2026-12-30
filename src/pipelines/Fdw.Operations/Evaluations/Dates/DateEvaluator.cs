using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// Measures a subject for Date (FDW-9500): where its moment falls against the evaluation's moment, both read in the evaluation's zone and compared at its granularity. A rule
/// matches on the relation (for example <c>relation Equal After</c>) or on how far the two are apart.
/// </summary>
public sealed class DateEvaluator : EvaluatorBase<IEvaluationSubject, DateEvaluationConfiguration>
{
    /// <summary>Where the moment of what is judged falls: the name of the <see cref="DateRelations"/> option that holds.</summary>
    public const string Relation = "relation";

    /// <summary>The moment of what is judged.</summary>
    public const string At = "at";

    /// <summary>How far the moment of what is judged is from the evaluation's moment; below zero before it.</summary>
    public const string Offset = "offset";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(Relation, EvaluationValueKinds.ByName("Text"), string.Empty, "Where the moment of what is judged falls against the evaluation's moment, at its granularity: Before, On or After."),
        new EvaluationField(At, EvaluationValueKinds.ByName("Moment"), "time", "The moment of what is judged."),
        new EvaluationField(Offset, EvaluationValueKinds.ByName("Duration"), "time", "How far the moment of what is judged is from the evaluation's moment; below zero when before it."),
    ];

    private readonly TimeZoneInfo _zone;
    private readonly IDateGranularity _granularity;

    /// <summary>Initializes a new instance of the <see cref="DateEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="zone">The zone its factory found for it.</param>
    /// <param name="granularity">The granularity its factory found for it.</param>
    /// <param name="logger">The logger.</param>
    public DateEvaluator(DateEvaluationConfiguration configuration, TimeZoneInfo zone, IDateGranularity granularity, ILogger<DateEvaluator> logger)
        : base(configuration, logger)
    {
        _zone = zone;
        _granularity = granularity;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result<Measurement>> Measure(IEvaluationSubject subject, CancellationToken cancellationToken = default)
    {
        var comparison = _granularity.Compare(subject.At, Configuration.Moment, _zone);
        var relation = DateRelations.All().Single(option => option.Holds(comparison));
        EvaluationLog<EvaluatorBase<IEvaluationSubject, DateEvaluationConfiguration>>.DateMeasured(Logger, Configuration.Name, subject.At, relation.Name, Configuration.Moment, _zone.Id, _granularity.Name);
        return Task.FromResult<Result<Measurement>>(Result<Measurement>.Succeeded(Measurement.Of(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [Relation] = relation.Name,
            [At] = subject.At,
            [Offset] = subject.At - Configuration.Moment,
        })));
    }
}
