using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Transformations;

/// <summary>
/// Static logger class for field transformer operations.
/// EventId range: 5431-5461 (DataSet sub-range).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATASETS")]
public static partial class FieldTransformerLog<T>
{
    // ========================================================================
    // FromUnixMilliseconds (5431-5432)
    // ========================================================================

    /// <summary>
    /// Logs that the input value is null when a numeric epoch-milliseconds value is required.
    /// </summary>
    [MessageLogging(
        EventId = 21000,
        Level = LogLevel.Error,
        Message = "FromUnixMilliseconds: input value is null; a numeric epoch-milliseconds value is required")]
    public static partial IGenericMessage InputIsNull(ILogger<T> logger);

    /// <summary>
    /// Logs that the input value cannot be converted to a long epoch-milliseconds value.
    /// </summary>
    [MessageLogging(
        EventId = 21104,
        Level = LogLevel.Error,
        Message = "FromUnixMilliseconds: cannot convert input of type '{inputTypeName}' to long; provide a numeric epoch-milliseconds value")]
    public static partial IGenericMessage InputNotConvertibleToLong(ILogger<T> logger, string inputTypeName);

    /// <summary>A date and time without an offset reached a transform that gives a moment, and the transform's settings give no zone it exists in (FDW-10370).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="transformName">The transform.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 21001,
        Level = LogLevel.Error,
        Message = "The '{transformName}' transform was given a date and time without a time zone offset, and no zone is assumed: set 'sourceZone' to the time zone of the source. A time that zone skips when its clocks go forward is refused too")]
    public static partial IGenericMessage SourceTimeZoneRequired(ILogger<T> logger, string transformName);

    // ========================================================================
    // Division (91007)
    // ========================================================================

    /// <summary>A transform was asked to divide by a zero divisor. This is a failure, never a null or zero result.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="transformName">The transform that was asked to divide.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 21105,
        Level = LogLevel.Error,
        Message = "Division by zero in the '{transformName}' transform: its divisor is zero")]
    public static partial IGenericMessage DivisionByZero(ILogger<T> logger, string transformName);

    // ========================================================================
    // Parameter injection (91010-91011)
    // ========================================================================

    /// <summary>The name parameter was not supplied.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 61007,
        Level = LogLevel.Error,
        Message = "Parameter transform requires a 'name' parameter naming the run value to inject; none was supplied")]
    public static partial IGenericMessage ParameterNameMissing(ILogger<T> logger);

    /// <summary>The named run value does not exist.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The name that was asked for.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 61008,
        Level = LogLevel.Error,
        Message = "Parameter transform was asked for '{name}', which is not a run value. Valid names are operatingDate and now")]
    public static partial IGenericMessage ParameterNameUnknown(ILogger<T> logger, string name);
}
