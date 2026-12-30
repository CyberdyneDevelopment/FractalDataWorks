using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Logging;

/// <summary>
/// Messages of the Quality evaluation types (FDW-9497): the settings a type refuses when an evaluation is configured or built, and each check of a data set.
/// </summary>
/// <remarks>The numbers choose the answer's status (<c>Category = Id / 10000</c>): 12xxx is information, 22xxx a refused setting (400).</remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("QUALITY")]
public static partial class QualityEvaluationLog<T>
{
    /// <summary>Logs that a quality check judged a data set.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="outcome">How the check ended.</param>
    /// <param name="passed">The rows that met the check.</param>
    /// <param name="failed">The rows that did not.</param>
    /// <param name="skipped">The rows the check did not judge.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 12001, Level = LogLevel.Debug, Message = "The quality evaluation '{evaluation}' checked a data set: {outcome}, {passed} rows passed, {failed} failed, {skipped} not judged")]
    public static partial IGenericMessage Checked(ILogger<T> logger, string evaluation, string outcome, int passed, int failed, int skipped);

    /// <summary>Logs that a quality evaluation states a severity that is not a quality severity.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="severity">The severity it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22001, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: its severity '{severity}' is not a quality severity",
        ClientMessage = "The severity is not a quality severity; the rule types route lists them")]
    public static partial IGenericMessage SeverityUnknown(ILogger<T> logger, string evaluation, string severity);

    /// <summary>Logs that a quality evaluation that reads a field states none.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="type">Its evaluation type.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22002, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' of the type {type} is refused: it states no field to read",
        ClientMessage = "This rule type reads a field, and the rule states none")]
    public static partial IGenericMessage FieldNotStated(ILogger<T> logger, string evaluation, string type);

    /// <summary>Logs that a quality evaluation that checks a range states neither limit.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="type">Its evaluation type.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22003, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' of the type {type} is refused: it states neither the lowest nor the highest allowed value; it states at least one",
        ClientMessage = "This rule type checks a range, and the rule states neither limit; state at least one")]
    public static partial IGenericMessage LimitsNotStated(ILogger<T> logger, string evaluation, string type);

    /// <summary>Logs that a limit a quality evaluation states is not a number.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="value">The value it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22004, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: its {setting} '{value}' is not a number this rule type reads",
        ClientMessage = "A limit of the rule is not a number this rule type reads")]
    public static partial IGenericMessage LimitNotANumber(ILogger<T> logger, string evaluation, string setting, string value);

    /// <summary>Logs that the lowest limit of a quality evaluation is above its highest.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="lowest">The lowest limit it states.</param>
    /// <param name="highest">The highest limit it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22005, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: its lowest limit {lowest} is above its highest limit {highest}",
        ClientMessage = "The rule's lowest limit is above its highest limit")]
    public static partial IGenericMessage LimitsReversed(ILogger<T> logger, string evaluation, string lowest, string highest);

    /// <summary>Logs that a MatchesPattern evaluation states no pattern.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22006, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: it states no pattern the field must match",
        ClientMessage = "The rule states no pattern")]
    public static partial IGenericMessage PatternNotStated(ILogger<T> logger, string evaluation);

    /// <summary>Logs that the pattern of a MatchesPattern evaluation is not a valid regular expression.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="reason">Why the pattern is not valid.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22007, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: its pattern is not a valid regular expression: {reason}",
        ClientMessage = "The rule's pattern is not a valid regular expression")]
    public static partial IGenericMessage PatternInvalid(ILogger<T> logger, string evaluation, string reason);

    /// <summary>Logs that an InReferenceSet evaluation states no allowed value.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22008, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: it states no allowed value; it states at least one",
        ClientMessage = "The rule states no allowed value; state at least one")]
    public static partial IGenericMessage ReferenceValuesNotStated(ILogger<T> logger, string evaluation);

    /// <summary>Logs that the highest share a NullPercentageBelow evaluation allows is not a percentage.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="percentage">The share it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22009, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: its highest allowed share of null values, {percentage}, is not between 0 and 100",
        ClientMessage = "The rule's highest allowed share of null values is not between 0 and 100")]
    public static partial IGenericMessage PercentageOutOfRange(ILogger<T> logger, string evaluation, double percentage);

    /// <summary>Logs that a CustomExpression evaluation states no expression.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22010, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: it states no expression",
        ClientMessage = "The rule states no expression")]
    public static partial IGenericMessage ExpressionNotStated(ILogger<T> logger, string evaluation);

    /// <summary>Logs that the time a MatchesPattern evaluation allows a match is not positive.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="milliseconds">The time it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22012, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: the time it allows a match, {milliseconds} ms, is not above 0",
        ClientMessage = "The time the rule allows a match is not above 0")]
    public static partial IGenericMessage MatchTimeoutNotPositive(ILogger<T> logger, string evaluation, int milliseconds);

    /// <summary>Logs that a count limit of a quality evaluation is below 0.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="value">The value it states.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 22013, Level = LogLevel.Warning,
        Message = "The quality evaluation '{evaluation}' is refused: its {setting} {value} is below 0, which no count can be",
        ClientMessage = "A count limit of the rule is below 0")]
    public static partial IGenericMessage CountNegative(ILogger<T> logger, string evaluation, string setting, long value);
}
