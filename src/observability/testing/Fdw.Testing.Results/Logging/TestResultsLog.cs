using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.Results.Logging;

/// <summary>
/// The test results package's messages (FDW-9685, moved from TechCom's TestResultLog with the reader). Numbers follow the result-code
/// catalogue: what is read takes the open 11000 band, and each reason a result file or its places are refused has its own 20000-band
/// message. Nothing of a refused file is kept.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TESTRESULTS")]
public static partial class TestResultsLog<T>
{
    /// <summary>Logs a result file read whole.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "[Test results] Read {lines} lines of {format} written by {implementation} (protocol {protocolVersion}): {scenarios} scenarios")]
    public static partial IGenericMessage FileRead(ILogger<T> logger, int lines, string format, string implementation, string protocolVersion, int scenarios);

    /// <summary>Logs a run's scenarios placed: each feature file made repo-relative and each place hashed.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug,
        Message = "[Test results] Placed {scenarios} scenarios of a {format} run in {features} feature files")]
    public static partial IGenericMessage RunPlaced(ILogger<T> logger, int scenarios, string format, int features);

    /// <summary>Logs a result file with a line that is not JSON.</summary>
    [MessageLogging(EventId = 20002, Level = LogLevel.Error,
        Message = "[Test results] Line {line} of the result file is not JSON: {error}",
        ClientMessage = "Line {line} of the result file is not JSON: {error}")]
    public static partial IGenericMessage LineNotJson(ILogger<T> logger, int line, string error);

    /// <summary>Logs a result file cut off before its run finished: nothing of it is kept.</summary>
    [MessageLogging(EventId = 20003, Level = LogLevel.Error,
        Message = "[Test results] The result file has no testRunFinished: the run was cut off",
        ClientMessage = "The result file has no testRunFinished, so the run was cut off before it ended; nothing of it is kept")]
    public static partial IGenericMessage RunNotFinished(ILogger<T> logger);

    /// <summary>Logs a result file with a feature file that did not parse, which makes no scenario.</summary>
    [MessageLogging(EventId = 20004, Level = LogLevel.Error,
        Message = "[Test results] {uri} did not parse: {error}",
        ClientMessage = "The feature file {uri} did not parse, so its scenarios never ran: {error}")]
    public static partial IGenericMessage FeatureNotParsed(ILogger<T> logger, string uri, string error);

    /// <summary>Logs two scenarios of one result file at the same place, which are never told apart by a guess.</summary>
    [MessageLogging(EventId = 20005, Level = LogLevel.Error,
        Message = "[Test results] Two scenarios of {uri} are at the same place: {place}",
        ClientMessage = "Two scenarios of {uri} are at the same place ({place}), so their results cannot be told apart")]
    public static partial IGenericMessage ScenarioPlaceRepeated(ILogger<T> logger, string uri, string place);

    /// <summary>Logs a result file with no meta message stating its formatter and protocol version.</summary>
    [MessageLogging(EventId = 20006, Level = LogLevel.Error,
        Message = "[Test results] The result file has no meta message stating its formatter and protocol version",
        ClientMessage = "The result file has no meta message stating the formatter that wrote it and its protocol version")]
    public static partial IGenericMessage MetaMissing(ILogger<T> logger);

    /// <summary>Logs a step result with a status the protocol does not declare.</summary>
    [MessageLogging(EventId = 20007, Level = LogLevel.Error,
        Message = "[Test results] A step result has the status {status}",
        ClientMessage = "A step result has the status {status}, which is not one Cucumber Messages declares")]
    public static partial IGenericMessage StatusNotDeclared(ILogger<T> logger, string status);

    /// <summary>Logs a result file that refers to something it does not declare.</summary>
    [MessageLogging(EventId = 20008, Level = LogLevel.Error,
        Message = "[Test results] The result file refers to {what} {id} but does not declare it",
        ClientMessage = "The result file refers to {what} {id} but does not declare it")]
    public static partial IGenericMessage NotDeclared(ILogger<T> logger, string what, string id);

    /// <summary>Logs a scenario the result file gives more than one test case, which are never chosen between by a guess.</summary>
    [MessageLogging(EventId = 20010, Level = LogLevel.Error,
        Message = "[Test results] The scenario {name} of {uri} has more than one test case",
        ClientMessage = "The scenario {name} of {uri} has more than one test case in the result file, so which one ran cannot be told")]
    public static partial IGenericMessage TestCaseRepeated(ILogger<T> logger, string uri, string name);

    /// <summary>Logs an absolute feature file path when no checkout root was stated to make it repo-relative.</summary>
    [MessageLogging(EventId = 20011, Level = LogLevel.Error,
        Message = "[Test results] The feature file {uri} is an absolute path and no checkout root was stated",
        ClientMessage = "The feature file {uri} is an absolute path; state the folder the repository was checked out to so it can be made repo-relative")]
    public static partial IGenericMessage CheckoutRootNotStated(ILogger<T> logger, string uri);

    /// <summary>Logs an absolute feature file path that is not under the stated checkout root.</summary>
    [MessageLogging(EventId = 20012, Level = LogLevel.Error,
        Message = "[Test results] The feature file {uri} is not under the checkout root {root}",
        ClientMessage = "The feature file {uri} is not under the folder the repository was checked out to ({root}), so it has no place in the repository")]
    public static partial IGenericMessage OutsideCheckoutRoot(ILogger<T> logger, string uri, string root);

    /// <summary>Logs a feature file path that climbs out of its folder (a .. segment), which is never resolved by a guess.</summary>
    [MessageLogging(EventId = 20013, Level = LogLevel.Error,
        Message = "[Test results] The feature file {uri} has a .. segment",
        ClientMessage = "The feature file {uri} climbs out of its folder (..), so its place in the repository cannot be told")]
    public static partial IGenericMessage PathClimbsOut(ILogger<T> logger, string uri);

    /// <summary>Logs a feature file path with a scheme other than file: (classpath:...), which has no place in the repository.</summary>
    [MessageLogging(EventId = 20014, Level = LogLevel.Error,
        Message = "[Test results] The feature file {uri} is a {scheme} URI",
        ClientMessage = "The feature file {uri} is a {scheme} URI; only a path or a file: URI has a place in the repository")]
    public static partial IGenericMessage SchemeNotPlaced(ILogger<T> logger, string uri, string scheme);
}
