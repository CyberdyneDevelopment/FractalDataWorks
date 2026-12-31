using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// The DateWindow evaluation type (FDW-9500): whether the moment of what is judged is inside a window, a Fixed one from one moment to another or a Recurring one on days of
/// the week between two wall times of a stated zone. It judges every subject, since every subject has a moment.
/// </summary>
[Implementation(typeof(EvaluationTypes), "DateWindow")]
public sealed class DateWindowEvaluationType : EvaluationTypeOptionBase<IEvaluationSubject, DateWindowEvaluator, DateWindowEvaluatorFactory, DateWindowEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DateWindowEvaluationType"/> class.</summary>
    public DateWindowEvaluationType()
        : base(
            "DateWindow",
            "Date window",
            "Whether the moment of what is judged is inside a window: a fixed one, or a recurring one on days of the week between two times of a stated zone.",
            judges: [.. EvaluationSubjects.All().Select(subject => subject.Name)],
            fields: DateWindowEvaluator.Fields,
            configurationFields:
            [
                new EvaluationConfigurationField(
                    nameof(DateWindowEvaluationConfiguration.WindowKind), typeof(string), true, "The window's shape.", [.. DateWindowKinds.All().Select(kind => kind.Name)]),
                new EvaluationConfigurationField(nameof(DateWindowEvaluationConfiguration.StartsAt), typeof(DateTimeOffset), false, "When a Fixed window opens; a Recurring window states none.", []),
                new EvaluationConfigurationField(nameof(DateWindowEvaluationConfiguration.EndsAt), typeof(DateTimeOffset), false, "When a Fixed window closes; a Recurring window states none.", []),
                new EvaluationConfigurationField(nameof(DateWindowEvaluationConfiguration.FromTime), typeof(TimeOnly), false, "The time a Recurring window opens on each of its days; a Fixed window states none.", []),
                new EvaluationConfigurationField(
                    nameof(DateWindowEvaluationConfiguration.ToTime), typeof(TimeOnly), false, "The time a Recurring window closes; earlier than FromTime, it closes on the next day. A Fixed window states none.", []),
                new EvaluationConfigurationField(nameof(DateWindowEvaluationConfiguration.TimeZone), typeof(string), true, "The time zone the window is read in, as the server knows it (for example Europe/London).", []),
                new EvaluationConfigurationField(
                    nameof(DateWindowEvaluationConfiguration.Days), typeof(string), false, "The days a Recurring window is open on, at least one; a Fixed window states none.", [.. WeekDays.All().Select(day => day.Name)],
                    ConfigurationFieldKinds.ByName("ValueList"), [], null),
            ])
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The zone must be one the server knows (<c>TimeZoneUnknown</c>, OPS-20025) and the kind an option (<c>EvaluationConfigurationInvalid</c>); the window must state what its
    /// kind states and nothing else (<c>DateWindowInvalid</c>, OPS-20026).
    /// </remarks>
    [ReturnsResultCodes(20020, 90002, 91010)]
    [ReturnsResultCodeRange(20025, 20026)]
    public override Task<Result> Check(IEvaluationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (configuration is not DateWindowEvaluationConfiguration window)
        {
            return Task.FromResult(Refused(configuration.Name, nameof(DateWindowEvaluationConfiguration), "is not a DateWindow evaluation's configuration", logger));
        }

        var zone = DateEvaluationChecks.Zone(window.Name, window.TimeZone, logger);
        if (!zone.HasSucceeded(out _))
        {
            return Task.FromResult(zone.PassUp());
        }

        var unknownDay = window.Days.FirstOrDefault(stated => !WeekDays.All().Any(day => string.Equals(day.Name, stated.Day, StringComparison.Ordinal)));
        if (unknownDay is not null)
        {
            return Task.FromResult(Refused(window.Name, nameof(DateWindowEvaluationConfiguration.Days), $"states '{unknownDay.Day}', which is not one of {string.Join(", ", WeekDays.All().Select(day => day.Name))}", logger));
        }

        var kind = DateEvaluationChecks.Kind(window, logger);
        return Task.FromResult(!kind.HasSucceeded(out var kindValue) || kindValue is not { } shape ? kind.PassUp() : DateEvaluationChecks.Shape(window, shape, logger));
    }

    /// <inheritdoc/>
    /// <remarks>Days is stated as the names of the days, each a child row of its own; every other member is read as the base reads it.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result ReadMember(DateWindowEvaluationConfiguration configuration, EvaluationConfigurationField field, JsonElement value, string evaluation, ILogger logger)
    {
        if (!string.Equals(field.Name, nameof(DateWindowEvaluationConfiguration.Days), StringComparison.Ordinal))
        {
            return base.ReadMember(configuration, field, value, evaluation, logger);
        }

        var days = ReadTexts(field, value, evaluation, logger);
        if (!days.HasSucceeded(out var daysValue) || daysValue is not { } names)
        {
            return days.PassUp();
        }

        configuration.Days = [.. names.Select(day => new DateWindowEvaluationDayConfiguration { Id = Guid.CreateVersion7(), Day = day })];
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    /// <remarks>Days is written as the names of the days, as a request states them.</remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected override Result<JsonNode?> WriteMember(DateWindowEvaluationConfiguration configuration, EvaluationConfigurationField field, ILogger logger)
        => string.Equals(field.Name, nameof(DateWindowEvaluationConfiguration.Days), StringComparison.Ordinal)
            ? Result<JsonNode?>.Succeeded(new JsonArray([.. configuration.Days.Select(day => JsonValue.Create(day.Day))]))
            : base.WriteMember(configuration, field, logger);
}
