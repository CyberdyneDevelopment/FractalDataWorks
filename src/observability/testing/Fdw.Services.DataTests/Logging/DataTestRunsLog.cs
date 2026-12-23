using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.DataTests.Logging;

/// <summary>What running a saved suite reports.</summary>
[ExcludeFromCodeCoverage]
[MessageLoggingTypeCode("DATATESTRUNS")]
public static partial class DataTestRunsLog
{
    /// <summary>No saved suite has the name.</summary>
    [MessageLogging(EventId = 32201, Level = LogLevel.Error, Message = "No data test suite '{suite}' is saved")]
    public static partial IGenericMessage SuiteNotFound(ILogger logger, string suite);

    /// <summary>The caller states no tenant.</summary>
    [MessageLogging(EventId = 22202, Level = LogLevel.Error,
        Message = "Data test suite '{suite}' was not run: a test runs in the caller's tenant, and the caller has none")]
    public static partial IGenericMessage CallerHasNoTenant(ILogger logger, string suite);

    /// <summary>A run started.</summary>
    [MessageLogging(EventId = 22203, Level = LogLevel.Information, Message = "Data test run {executionId} of suite '{suite}' started with {scenarios} scenarios")]
    public static partial IGenericMessage RunStarted(ILogger logger, Guid executionId, string suite, int scenarios);

    /// <summary>A run ended.</summary>
    [MessageLogging(EventId = 22204, Level = LogLevel.Information, Message = "Data test run {executionId} of suite '{suite}' ended {state}")]
    public static partial IGenericMessage RunEnded(ILogger logger, Guid executionId, string suite, string state);

    /// <summary>A scenario did not pass.</summary>
    [MessageLogging(EventId = 22205, Level = LogLevel.Information, Message = "Scenario '{scenario}' is {outcome} at step '{step}': {reason}")]
    public static partial IGenericMessage ScenarioStopped(ILogger logger, string scenario, string outcome, string step, string reason);

    /// <summary>A scenario was not run because the run was cancelled.</summary>
    [MessageLogging(EventId = 22206, Level = LogLevel.Information, Message = "Scenario '{scenario}' was not run: the run was cancelled")]
    public static partial IGenericMessage ScenarioNotRun(ILogger logger, string scenario);

    /// <summary>A scenario was running when the run was cancelled.</summary>
    [MessageLogging(EventId = 22207, Level = LogLevel.Information, Message = "Scenario '{scenario}' was cancelled while it ran")]
    public static partial IGenericMessage ScenarioCancelled(ILogger logger, string scenario);

    /// <summary>A step threw.</summary>
    [MessageLogging(EventId = 22208, Level = LogLevel.Error, Message = "Data test run {executionId}: scenario '{scenario}' threw")]
    public static partial IGenericMessage ScenarioThrew(ILogger logger, Exception exception, Guid executionId, string scenario);

    /// <summary>A run was told to stop.</summary>
    [MessageLogging(EventId = 22209, Level = LogLevel.Information, Message = "Data test run {executionId} was told to stop")]
    public static partial IGenericMessage CancelRequested(ILogger logger, Guid executionId);

    /// <summary>The run is not running here.</summary>
    [MessageLogging(EventId = 22210, Level = LogLevel.Warning, Message = "Data test run {executionId} cannot be told to {action}: it is not running here")]
    public static partial IGenericMessage RunNotHeld(ILogger logger, Guid executionId, string action);

    /// <summary>A data test run has no pause.</summary>
    [MessageLogging(EventId = 22211, Level = LogLevel.Warning, Message = "Data test run {executionId} cannot be told to {action}: a data test run is not paused")]
    public static partial IGenericMessage RunCannotPause(ILogger logger, Guid executionId, string action);

    /// <summary>No data test run executionId is recorded.</summary>
    [MessageLogging(EventId = 32212, Level = LogLevel.Error, Message = "No data test run {executionId} is recorded")]
    public static partial IGenericMessage RunNotFound(ILogger logger, Guid executionId);

    /// <summary>Data test suite suite was not started.</summary>
    [MessageLogging(EventId = 152213, Level = LogLevel.Warning, Message = "Data test suite '{suite}' was not started: this host already runs {places} data test runs at once")]
    public static partial IGenericMessage RunsFull(ILogger logger, string suite, int places);

    /// <summary>Data test run executionId ended with an exception.</summary>
    [MessageLogging(EventId = 22214, Level = LogLevel.Error, Message = "Data test run {executionId} ended with an exception")]
    public static partial IGenericMessage RunEndedWithException(ILogger logger, Exception exception, Guid executionId);

    /// <summary>Data test run executionId could not be run or recorded.</summary>
    [MessageLogging(EventId = 22215, Level = LogLevel.Error, Message = "Data test run {executionId} could not be run or recorded: {reason}")]
    public static partial IGenericMessage RunNotRecorded(ILogger logger, Guid executionId, string reason);

    /// <summary>key is stated.</summary>
    [MessageLogging(EventId = 62216, Level = LogLevel.Error, Message = "'{key}' is '{stated}': it must be a whole number above zero")]
    public static partial IGenericMessage RunsAtOnceNotACount(ILogger logger, string key, string stated);

    /// <summary>Data test run executionId.</summary>
    [MessageLogging(EventId = 92217, Level = LogLevel.Error, Message = "Data test run {executionId}: the record of item {itemId} does not hold its ordinal or text")]
    public static partial IGenericMessage RecordIncomplete(ILogger logger, Guid executionId, Guid itemId);

    /// <summary>The host stopped waiting with runs data test runs still ending.</summary>
    [MessageLogging(EventId = 22218, Level = LogLevel.Warning, Message = "The host stopped waiting with {runs} data test runs still ending")]
    public static partial IGenericMessage StopCutOff(ILogger logger, int runs);

    /// <summary>Scenarios of a run did not pass.</summary>
    [MessageLogging(EventId = 22219, Level = LogLevel.Warning, Message = "Data test run {executionId}: {notPassed} of {scenarios} scenarios did not pass")]
    public static partial IGenericMessage RunNotPassed(ILogger logger, Guid executionId, int notPassed, int scenarios);

    /// <summary>A run was cancelled.</summary>
    [MessageLogging(EventId = 22220, Level = LogLevel.Warning, Message = "Data test run {executionId} was cancelled: {ended} of {scenarios} scenarios had ended")]
    public static partial IGenericMessage RunCancelled(ILogger logger, Guid executionId, int ended, int scenarios);
}
