using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Xunit.Logging;

/// <summary>The messages of a generated data test (FDW-9694).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATATESTXUNIT")]
internal static partial class DataTestXunitLog<T>
{
    /// <summary>Logs a test assembly that declares no connection.</summary>
    [MessageLogging(EventId = 22200, Level = LogLevel.Error,
        Message = "The connection is missing: '{assembly}' declares no public class that implements IDataTestConnection",
        ClientMessage = "The connection is missing: '{assembly}' declares no public class that implements IDataTestConnection")]
    internal static partial IGenericMessage NoConnection(ILogger<T> logger, string assembly);

    /// <summary>Logs a test assembly that declares more than one connection.</summary>
    [MessageLogging(EventId = 22201, Level = LogLevel.Error,
        Message = "'{assembly}' declares more than one IDataTestConnection: {connections}",
        ClientMessage = "'{assembly}' declares more than one IDataTestConnection: {connections}")]
    internal static partial IGenericMessage SeveralConnections(ILogger<T> logger, string assembly, string connections);

    /// <summary>Logs a connection class that cannot be made.</summary>
    [MessageLogging(EventId = 22202, Level = LogLevel.Error,
        Message = "The connection '{connection}' has no public parameterless constructor",
        ClientMessage = "The connection '{connection}' has no public parameterless constructor")]
    internal static partial IGenericMessage ConnectionNotMade(ILogger<T> logger, string connection);

    /// <summary>Logs a line that holds no scenario.</summary>
    [MessageLogging(EventId = 22203, Level = LogLevel.Error,
        Message = "'{uri}' holds no scenario or Examples row at line {line}",
        ClientMessage = "'{uri}' holds no scenario or Examples row at line {line}")]
    internal static partial IGenericMessage NoScenarioAtLine(ILogger<T> logger, string uri, int line);

    /// <summary>Logs a scenario that did not pass.</summary>
    [MessageLogging(EventId = 22204, Level = LogLevel.Warning,
        Message = "The scenario '{scenario}' ended {outcome} at the step '{step}' ({uri}, line {line}): {reason}",
        ClientMessage = "The scenario '{scenario}' ended {outcome} at the step '{step}' ({uri}, line {line}): {reason}")]
    internal static partial IGenericMessage ScenarioFailed(
        ILogger<T> logger, string scenario, string outcome, string step, string uri, long line, string reason);

    /// <summary>Logs a scenario with no step that stopped it and no pass.</summary>
    [MessageLogging(EventId = 22205, Level = LogLevel.Warning,
        Message = "The scenario '{scenario}' ended {outcome}",
        ClientMessage = "The scenario '{scenario}' ended {outcome}")]
    internal static partial IGenericMessage ScenarioNotRun(ILogger<T> logger, string scenario, string outcome);

    /// <summary>Logs a messages file that could not be written.</summary>
    [MessageLogging(EventId = 22206, Level = LogLevel.Error,
        Message = "The Cucumber Messages file '{path}' could not be written",
        ClientMessage = "The Cucumber Messages file '{path}' could not be written")]
    internal static partial IGenericMessage MessagesNotWritten(ILogger<T> logger, Exception exception, string path);
}
