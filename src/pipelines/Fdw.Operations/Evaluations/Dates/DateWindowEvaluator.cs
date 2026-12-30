using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// Measures a subject for DateWindow (FDW-9500): whether its moment is inside the occurrence of the window that holds it, that occurrence (or the next, when none holds it),
/// and how long until its edge: the end when inside or after it, the start when before it.
/// </summary>
public sealed class DateWindowEvaluator : EvaluatorBase<IEvaluationSubject, DateWindowEvaluationConfiguration>
{
    /// <summary>Whether the moment of what is judged is inside the window.</summary>
    public const string Inside = "inside";

    /// <summary>When the occurrence that holds the moment opens, or the next one when none holds it.</summary>
    public const string WindowStart = "windowStart";

    /// <summary>When that occurrence closes.</summary>
    public const string WindowEnd = "windowEnd";

    /// <summary>How long from the moment to the occurrence's edge: its end when inside or after it (below zero after: a Fixed window that has closed), its start when before it.</summary>
    public const string UntilEdge = "untilEdge";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(Inside, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether the moment of what is judged is inside the window."),
        new EvaluationField(WindowStart, EvaluationValueKinds.ByName("Moment"), "time", "When the occurrence of the window that holds the moment opens, or the next one when none holds it."),
        new EvaluationField(WindowEnd, EvaluationValueKinds.ByName("Moment"), "time", "When that occurrence closes."),
        new EvaluationField(UntilEdge, EvaluationValueKinds.ByName("Duration"), "time", "How long from the moment to the occurrence's edge: its end when inside or after it (below zero after), its start when before it."),
    ];

    private readonly TimeZoneInfo _zone;
    private readonly IDateWindowKind _kind;

    /// <summary>Initializes a new instance of the <see cref="DateWindowEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration, whose window its factory found well formed.</param>
    /// <param name="zone">The zone its factory found for it.</param>
    /// <param name="kind">The window's kind.</param>
    /// <param name="logger">The logger.</param>
    public DateWindowEvaluator(DateWindowEvaluationConfiguration configuration, TimeZoneInfo zone, IDateWindowKind kind, ILogger<DateWindowEvaluator> logger)
        : base(configuration, logger)
    {
        _zone = zone;
        _kind = kind;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<Measurement>> Measure(IEvaluationSubject subject, CancellationToken cancellationToken = default)
    {
        var located = _kind.Locate(Configuration, subject.At, _zone, Logger);
        if (!located.HasSucceeded(out var locatedValue) || locatedValue is not { } occurrence)
        {
            return Task.FromResult(located.PassUp<Measurement>());
        }

        var inside = occurrence.Holds(subject.At);
        EvaluationLog<EvaluatorBase<IEvaluationSubject, DateWindowEvaluationConfiguration>>.DateWindowMeasured(Logger, Configuration.Name, subject.At, inside, occurrence.Start, occurrence.End, _zone.Id);
        return Task.FromResult<Result<Measurement>>(Result<Measurement>.Succeeded(Measurement.Of(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [Inside] = inside,
            [WindowStart] = occurrence.Start,
            [WindowEnd] = occurrence.End,
            [UntilEdge] = (inside || subject.At >= occurrence.End ? occurrence.End : occurrence.Start) - subject.At,
        })));
    }
}
