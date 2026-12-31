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
/// Parses a string value to <see cref="DateTimeOffset"/>. A text without an offset is read in the source time zone, and is refused when none is given.
/// Returns null for a text that is not a date, rather than an error.
/// </summary>
[TypeOption(typeof(TransformationTypes), "ParseDateTimeOffset")]
public sealed class ParseDateTimeOffsetFieldTransformer : FieldTransformationBase
{
    private static readonly ILogger<ParseDateTimeOffsetFieldTransformer> Logger = NullLogger<ParseDateTimeOffsetFieldTransformer>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="ParseDateTimeOffsetFieldTransformer"/> class.
    /// </summary>
    public ParseDateTimeOffsetFieldTransformer()
        : base(
            name: "ParseDateTimeOffset",
            displayName: "Parse DateTimeOffset",
            description: "Parses a string value to DateTimeOffset. A text without an offset requires the source time zone. Returns null on parse failure.",
            category: "DateTime",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "culture",
                Kind = "Scalar",
                IsRequired = false,
                DisplayName = "Culture",
                HelpText = "Culture name for parsing (e.g., 'en-US'). Defaults to InvariantCulture.",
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

        if (input is not string s)
        {
            throw new InvalidOperationException(
                $"ParseDateTimeOffset expects a string input but received '{input.GetType().Name}'.");
        }

        var culture = ResolveCulture(context.Parameters);

        // RoundtripKind leaves a text without an offset Unspecified.
        if (!DateTime.TryParse(s, culture, DateTimeStyles.RoundtripKind, out var written))
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        var moment = written.Kind == DateTimeKind.Unspecified
            ? SourceTimeZone.Moment(written, SourceTimeZone.Of(context.Parameters))
            : DateTimeOffset.Parse(s, culture, DateTimeStyles.None);
        return Task.FromResult<Result<object?>>(moment is { } read
            ? Result<object?>.Succeeded(read)
            : Failure.From(FieldTransformerLog<ParseDateTimeOffsetFieldTransformer>.SourceTimeZoneRequired(Logger, Name)));
    }



    private static CultureInfo ResolveCulture(IReadOnlyDictionary<string, string> parameters)
    {
        if (parameters.TryGetValue("culture", out var cultureName) &&
            !string.IsNullOrWhiteSpace(cultureName))
        {
            return CultureInfo.GetCultureInfo(cultureName);
        }

        return CultureInfo.InvariantCulture;
    }
}
