using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions.Logging;

/// <summary>
/// A data test step whose text a keyword's grammar does not read (FDW-9686). Each says which keyword, phrase or parameter refused and why; the
/// step it is said of is Undefined with this message as its reason.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATATEST")]
internal static partial class DataTestGrammarLog<T>
{
    /// <summary>Logs a step text no phrase of its keyword reads.</summary>
    [MessageLogging(EventId = 21001, Level = LogLevel.Warning,
        Message = "'{keyword}' does not read '{text}': it reads {phrases}",
        ClientMessage = "'{keyword}' does not read '{text}': it reads {phrases}")]
    internal static partial IGenericMessage NoPhraseReads(ILogger<T> logger, string keyword, string text, string phrases);

    /// <summary>Logs a required parameter the step does not state.</summary>
    [MessageLogging(EventId = 21002, Level = LogLevel.Warning,
        Message = "'{keyword}' {pattern} needs the parameter '{parameter}', which the step does not state",
        ClientMessage = "'{keyword}' {pattern} needs the parameter '{parameter}', which the step does not state")]
    internal static partial IGenericMessage ParameterMissing(ILogger<T> logger, string keyword, string pattern, string parameter);

    /// <summary>Logs a data table under a step whose phrase reads none.</summary>
    [MessageLogging(EventId = 21003, Level = LogLevel.Warning,
        Message = "'{keyword}' {pattern} reads no data table, and the step carries one",
        ClientMessage = "'{keyword}' {pattern} reads no data table, and the step carries one")]
    internal static partial IGenericMessage TableNotTaken(ILogger<T> logger, string keyword, string pattern);

    /// <summary>Logs a doc string under a step: no data test phrase reads one.</summary>
    [MessageLogging(EventId = 21004, Level = LogLevel.Warning,
        Message = "'{keyword}' {pattern} reads no doc string, and the step carries one",
        ClientMessage = "'{keyword}' {pattern} reads no doc string, and the step carries one")]
    internal static partial IGenericMessage DocStringNotTaken(ILogger<T> logger, string keyword, string pattern);

    /// <summary>Logs a name written without its quotes.</summary>
    [MessageLogging(EventId = 21005, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a value in double quotes, and the step writes {value} without them",
        ClientMessage = "The parameter '{parameter}' takes a value in double quotes, and the step writes {value} without them")]
    internal static partial IGenericMessage NotQuoted(ILogger<T> logger, string parameter, string value);

    /// <summary>Logs a name that is empty.</summary>
    [MessageLogging(EventId = 21006, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a name, and the step writes an empty one",
        ClientMessage = "The parameter '{parameter}' takes a name, and the step writes an empty one")]
    internal static partial IGenericMessage NameEmpty(ILogger<T> logger, string parameter);

    /// <summary>Logs a value that is not a whole number.</summary>
    [MessageLogging(EventId = 21007, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a whole number, and '{value}' is not one",
        ClientMessage = "The parameter '{parameter}' takes a whole number, and '{value}' is not one")]
    internal static partial IGenericMessage NotAWholeNumber(ILogger<T> logger, string parameter, string value);

    /// <summary>Logs a value that is not a number.</summary>
    [MessageLogging(EventId = 21008, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a number, and '{value}' is not one",
        ClientMessage = "The parameter '{parameter}' takes a number, and '{value}' is not one")]
    internal static partial IGenericMessage NotANumber(ILogger<T> logger, string parameter, string value);

    /// <summary>Logs a value that is none of the declared row count comparisons.</summary>
    [MessageLogging(EventId = 21009, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a comparison ({known}), and '{value}' is none of them",
        ClientMessage = "The parameter '{parameter}' takes a comparison ({known}), and '{value}' is none of them")]
    internal static partial IGenericMessage NotAComparison(ILogger<T> logger, string parameter, string value, string known);

    /// <summary>Logs a data table handed to a parameter whose data type reads text.</summary>
    [MessageLogging(EventId = 21010, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' is of data type '{dataType}', which reads text, not a data table",
        ClientMessage = "The parameter '{parameter}' is of data type '{dataType}', which reads text, not a data table")]
    internal static partial IGenericMessage TableNotRead(ILogger<T> logger, string parameter, string dataType);

    /// <summary>Logs text handed to a parameter whose data type reads a data table.</summary>
    [MessageLogging(EventId = 21011, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' is of data type '{dataType}', which reads a data table, not text",
        ClientMessage = "The parameter '{parameter}' is of data type '{dataType}', which reads a data table, not text")]
    internal static partial IGenericMessage TextNotRead(ILogger<T> logger, string parameter, string dataType);

    /// <summary>Logs a data table with no header row.</summary>
    [MessageLogging(EventId = 21012, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a data table whose first row names its columns, and the table has no rows",
        ClientMessage = "The parameter '{parameter}' takes a data table whose first row names its columns, and the table has no rows")]
    internal static partial IGenericMessage TableHasNoHeader(ILogger<T> logger, string parameter);

    /// <summary>Logs a container's address that is not a data store, a path and a container.</summary>
    [MessageLogging(EventId = 21013, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes a container as \"store/path/container\", and {value} is not one",
        ClientMessage = "The parameter '{parameter}' takes a container as \"store/path/container\", and {value} is not one")]
    internal static partial IGenericMessage NotAnAddress(ILogger<T> logger, string parameter, string value);

    /// <summary>Logs a list of fields with an empty one.</summary>
    [MessageLogging(EventId = 21014, Level = LogLevel.Warning,
        Message = "The parameter '{parameter}' takes fields with a comma between them, and {value} holds an empty one",
        ClientMessage = "The parameter '{parameter}' takes fields with a comma between them, and {value} holds an empty one")]
    internal static partial IGenericMessage FieldEmpty(ILogger<T> logger, string parameter, string value);

    /// <summary>Logs a step a keyword read, on the ordinary path.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Trace,
        Message = "'{keyword}' read '{text}' by {pattern}")]
    internal static partial IGenericMessage StepRead(ILogger<T> logger, string keyword, string text, string pattern);
}
