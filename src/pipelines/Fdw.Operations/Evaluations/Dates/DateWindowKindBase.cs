using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>Base class for the options of <see cref="DateWindowKinds"/> (FDW-9500), using the CRTP pattern.</summary>
public abstract class DateWindowKindBase : TypeOptionBase<DateWindowKindBase>, IDateWindowKind
{
    /// <summary>Initializes a new instance of the <see cref="DateWindowKindBase"/> class.</summary>
    /// <param name="name">The option name, as the evaluation's configuration states it.</param>
    /// <param name="description">The shape, as the console shows it.</param>
    protected DateWindowKindBase(string name, string description)
        : base(name, name, description, "DateWindowKinds")
    {
    }

    /// <inheritdoc/>
    public abstract IReadOnlyList<string> Faults(DateWindowEvaluationConfiguration window);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<DateWindowOccurrence> Locate(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<IReadOnlyList<DateWindowOccurrence>> LastEnded(DateWindowEvaluationConfiguration window, DateTimeOffset at, TimeZoneInfo zone, ILogger logger);

    /// <summary>The refusal of a window that states too little to have an occurrence (<c>DateWindowInvalid</c>, OPS-20026).</summary>
    /// <param name="window">The evaluation's configuration.</param>
    /// <param name="reason">What it lacks.</param>
    /// <param name="logger">The logger the refusal writes its line to.</param>
    /// <returns>The refusal.</returns>
    [ReturnsResultCodes(20026)]
    protected static Result<DateWindowOccurrence> Invalid(DateWindowEvaluationConfiguration window, string reason, ILogger logger)
        => Failure.From(
            OperationsResultCodes.ByName("DateWindowInvalid"), logger, ResultDetails.Create("Evaluation", window.Name).With("Reason", reason));
}
