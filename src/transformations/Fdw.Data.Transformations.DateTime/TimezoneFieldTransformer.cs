using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>
/// Expresses a DateTime, DateTimeOffset, or parseable string value in a named time zone. A value without an offset is read in the source time zone,
/// and is refused when none is given.
/// </summary>
[TypeOption(typeof(TransformationTypes), "Timezone")]
public sealed class TimezoneFieldTransformer : FieldTransformationBase
{
    private static readonly ILogger<TimezoneFieldTransformer> Logger = NullLogger<TimezoneFieldTransformer>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimezoneFieldTransformer"/> class.
    /// </summary>
    public TimezoneFieldTransformer()
        : base(
            name: "Timezone",
            displayName: "Timezone",
            description: "Expresses a DateTime, DateTimeOffset, or parseable string value in a named time zone. A value without an offset requires the source time zone.",
            category: "DateTime",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "zone",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "Timezone",
                HelpText = "Target timezone name from TimeZoneTypes (e.g., UTC, Central, Eastern, Pacific, Mountain).",
            },
            SourceTimeZone.Definition)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21001)]
    public override Task<Result<object?>> Transform(
        object? input,
        TransformationContext context,
        CancellationToken cancellationToken = default)
    {
        if (input is null)
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        var timeZone = ResolveTimeZone(context.Parameters);

        return Task.FromResult<Result<object?>>(Moment(input, SourceTimeZone.Of(context.Parameters)) is { } moment
            ? Result<object?>.Succeeded(TimeZoneInfo.ConvertTime(moment, timeZone))
            : Failure.From(FieldTransformerLog<TimezoneFieldTransformer>.SourceTimeZoneRequired(Logger, Name)));
    }



    private static DateTimeOffset? Moment(object input, TimeZoneInfo? sourceZone)
    {
        var source = TimeZoneSourceKinds.OfValue(input);
        return ReferenceEquals(source, TimeZoneSourceKinds.NotFound)
            ? throw new InvalidOperationException(
                $"Cannot apply timezone to input of type '{input.GetType().Name}'. Expected DateTime, DateTimeOffset, or parseable string.")
            : source.Moment(input, sourceZone);
    }

    private static TimeZoneInfo ResolveTimeZone(IReadOnlyDictionary<string, string> parameters)
    {
        if (!parameters.TryGetValue("zone", out var zone) ||
            string.IsNullOrWhiteSpace(zone))
        {
            throw new InvalidOperationException("Timezone transform requires a 'zone' parameter.");
        }

        var zoneType = TimeZoneTypes.ByName(zone);
        if (string.Equals(zoneType.Name, "NotFound", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unknown timezone '{zone}'. Use TimeZoneTypes.All() for available options.");
        }

        return zoneType.Resolve();
    }
}
