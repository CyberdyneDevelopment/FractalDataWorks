using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Logging;

/// <summary>The messages of a data test run (FDW-9688).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATATESTRUN")]
internal static partial class DataTestRunLog<T>
{
    /// <summary>Logs a scenario starting.</summary>
    [MessageLogging(EventId = 22001, Level = LogLevel.Trace,
        Message = "Running the scenario '{scenario}' of {steps} step(s)",
        ClientMessage = "Running the scenario '{scenario}' of {steps} step(s)")]
    internal static partial IGenericMessage ScenarioStarted(ILogger<T> logger, string scenario, int steps);

    /// <summary>Logs how a scenario ended.</summary>
    [MessageLogging(EventId = 22002, Level = LogLevel.Information,
        Message = "The scenario '{scenario}' ended {outcome}",
        ClientMessage = "The scenario '{scenario}' ended {outcome}")]
    internal static partial IGenericMessage ScenarioEnded(ILogger<T> logger, string scenario, string outcome);

    /// <summary>Logs a step no executor runs.</summary>
    [MessageLogging(EventId = 22003, Level = LogLevel.Warning,
        Message = "No executor runs a step of type '{stepType}'",
        ClientMessage = "No executor runs a step of type '{stepType}'")]
    internal static partial IGenericMessage NoExecutor(ILogger<T> logger, string stepType);

    /// <summary>Logs a step more than one executor runs.</summary>
    [MessageLogging(EventId = 22004, Level = LogLevel.Warning,
        Message = "A step of type '{stepType}' is run by more than one executor: {executors}",
        ClientMessage = "A step of type '{stepType}' is run by more than one executor: {executors}")]
    internal static partial IGenericMessage SeveralExecutors(ILogger<T> logger, string stepType, string executors);

    /// <summary>Logs a data set that does not exist.</summary>
    [MessageLogging(EventId = 22005, Level = LogLevel.Warning,
        Message = "The data set '{dataSet}' does not exist",
        ClientMessage = "The data set '{dataSet}' does not exist")]
    internal static partial IGenericMessage DataSetNotFound(ILogger<T> logger, string dataSet);

    /// <summary>Logs a read that gave no record source.</summary>
    [MessageLogging(EventId = 22006, Level = LogLevel.Warning,
        Message = "Reading the data set '{dataSet}' gave no record source",
        ClientMessage = "Reading the data set '{dataSet}' gave no record source")]
    internal static partial IGenericMessage NoRecordSource(ILogger<T> logger, string dataSet);

    /// <summary>Logs a row count that does not hold.</summary>
    [MessageLogging(EventId = 22007, Level = LogLevel.Warning,
        Message = "The data set '{dataSet}' holds {rows} row(s), not {comparison} {count}",
        ClientMessage = "The data set '{dataSet}' holds {rows} row(s), not {comparison} {count}")]
    internal static partial IGenericMessage RowCountDiffers(ILogger<T> logger, string dataSet, long rows, string comparison, long count);

    /// <summary>Logs rows that match a filter no row was to match.</summary>
    [MessageLogging(EventId = 22008, Level = LogLevel.Warning,
        Message = "The data set '{dataSet}' has rows matching '{filter}'",
        ClientMessage = "The data set '{dataSet}' has rows matching '{filter}'")]
    internal static partial IGenericMessage RowsMatch(ILogger<T> logger, string dataSet, string filter);

    /// <summary>Logs a read of a container that gave no record source.</summary>
    [MessageLogging(EventId = 22009, Level = LogLevel.Warning,
        Message = "Reading the container '{container}' gave no record source",
        ClientMessage = "Reading the container '{container}' gave no record source")]
    internal static partial IGenericMessage NoContainerSource(ILogger<T> logger, string container);

    /// <summary>Logs a field the read of a container does not return.</summary>
    [MessageLogging(EventId = 22010, Level = LogLevel.Warning,
        Message = "The container '{container}' returns no field '{field}'",
        ClientMessage = "The container '{container}' returns no field '{field}'")]
    internal static partial IGenericMessage FieldNotReturned(ILogger<T> logger, string container, string field);

    /// <summary>Logs two rows that hold the same values in fields that hold each value once.</summary>
    [MessageLogging(EventId = 22011, Level = LogLevel.Warning,
        Message = "Two rows of the container '{container}' hold the same value in '{fields}': {values}",
        ClientMessage = "Two rows of the container '{container}' hold the same value in '{fields}': {values}")]
    internal static partial IGenericMessage ValuesRepeated(ILogger<T> logger, string container, string fields, string values);

    /// <summary>Logs a row with no value in a field that is never empty.</summary>
    [MessageLogging(EventId = 22012, Level = LogLevel.Warning,
        Message = "A row of the container '{container}' is empty in '{field}'",
        ClientMessage = "A row of the container '{container}' is empty in '{field}'")]
    internal static partial IGenericMessage FieldEmpty(ILogger<T> logger, string container, string field);

    /// <summary>Logs a value that refers to no row.</summary>
    [MessageLogging(EventId = 22013, Level = LogLevel.Warning,
        Message = "The container '{container}' holds {values} in '{fields}', and the container '{referenced}' holds no such row",
        ClientMessage = "The container '{container}' holds {values} in '{fields}', and the container '{referenced}' holds no such row")]
    internal static partial IGenericMessage ValueNotHeld(ILogger<T> logger, string container, string fields, string values, string referenced);

    /// <summary>Logs fields that cannot be compared one to one.</summary>
    [MessageLogging(EventId = 22014, Level = LogLevel.Warning,
        Message = "The fields '{fields}' and '{referencedFields}' are not the same number of fields",
        ClientMessage = "The fields '{fields}' and '{referencedFields}' are not the same number of fields")]
    internal static partial IGenericMessage FieldCountsDiffer(ILogger<T> logger, string fields, string referencedFields);

    /// <summary>Logs a parameter no filter could refer to.</summary>
    [MessageLogging(EventId = 22015, Level = LogLevel.Warning,
        Message = "No filter can refer to the parameter '{parameter}': it is made of letters, digits and underscores and does not start with a digit",
        ClientMessage = "No filter can refer to the parameter '{parameter}': it is made of letters, digits and underscores and does not start with a digit")]
    internal static partial IGenericMessage ParameterNotReferable(ILogger<T> logger, string parameter);

    /// <summary>Logs a parameter a scenario gives a second time.</summary>
    [MessageLogging(EventId = 22016, Level = LogLevel.Warning,
        Message = "The scenario already gives the parameter '{parameter}'",
        ClientMessage = "The scenario already gives the parameter '{parameter}'")]
    internal static partial IGenericMessage ParameterGivenTwice(ILogger<T> logger, string parameter);

    /// <summary>Logs a command a data test is refused, because it could write.</summary>
    [MessageLogging(EventId = 22017, Level = LogLevel.Warning,
        Message = "The test is refused: it would write to {target}, and a data test only reads",
        ClientMessage = "The test is refused: it would write to {target}, and a data test only reads")]
    internal static partial IGenericMessage WriteRefused(ILogger<T> logger, string target);

    /// <summary>Logs a connection that is not configured.</summary>
    [MessageLogging(EventId = 22018, Level = LogLevel.Warning,
        Message = "The connection '{connection}' is not configured",
        ClientMessage = "The connection '{connection}' is not configured")]
    internal static partial IGenericMessage ConnectionNotConfigured(ILogger<T> logger, string connection);

    /// <summary>Logs a scratch container that has the name of a data set.</summary>
    [MessageLogging(EventId = 22019, Level = LogLevel.Warning,
        Message = "A scratch container cannot have the name '{container}': a data set has it",
        ClientMessage = "A scratch container cannot have the name '{container}': a data set has it")]
    internal static partial IGenericMessage ScratchIsADataSet(ILogger<T> logger, string container);

    /// <summary>Logs a scratch container a scenario gives a second time.</summary>
    [MessageLogging(EventId = 22020, Level = LogLevel.Warning,
        Message = "The scenario already gives the scratch container '{container}'",
        ClientMessage = "The scenario already gives the scratch container '{container}'")]
    internal static partial IGenericMessage ScratchGivenTwice(ILogger<T> logger, string container);

    /// <summary>Logs a column a scratch container has twice.</summary>
    [MessageLogging(EventId = 22021, Level = LogLevel.Warning,
        Message = "The scratch container '{container}' has the column '{column}' twice",
        ClientMessage = "The scratch container '{container}' has the column '{column}' twice")]
    internal static partial IGenericMessage ScratchColumnTwice(ILogger<T> logger, string container, string column);
}
