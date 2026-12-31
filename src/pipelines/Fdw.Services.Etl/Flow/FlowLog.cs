using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// MessageLogging for the row-flow engine (FDW-1386): graph refusals, component failures and the end of a run. Every refusal is
/// logged and returned in the failure result.
/// EventId range: 20000–20001, 20901–20904, 20906–20908, 20910–20924, 20926, 20929, 20935–20936, 20939, 21000–21002, 21800, 30000, 70925, 70927–70928, 70933–70934, 90001; log lines 11007–11014 and 11017 (band 1), 21036-21039 for the decisions of FDW-6134 and 21047-21049 and 21052 for the targets of FDW-6135, 21045 and 21055-21059 for the Send component of FDW-6138. The Set variable calculation and script token messages (FDW-1957, FDW-1970) take the catalog's category numbers (RESULTCODE-CATALOG.md): 20000 and 20001 for a value that is missing or invalid, 30000 for a name that is not found, 90001 for an operation that failed, and 21000 and 21001 for this package's own missing and invalid values.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("FLOW")]
public static partial class FlowLog<T>
{
    /// <summary>Logs a graph that cannot run.</summary>
    [MessageLogging(EventId = 20901, Level = LogLevel.Error,
        Message = "The flow graph cannot run: {reason}", ClientMessage = "The flow graph cannot run")]
    public static partial IGenericMessage GraphInvalid(ILogger<T> logger, string reason);

    /// <summary>Logs a run asked for with a link capacity below one.</summary>
    [MessageLogging(EventId = 20902, Level = LogLevel.Error,
        Message = "A flow run buffers at least one batch per link; {capacity} was asked for", ClientMessage = "A flow run buffers at least one batch per link; {capacity} was asked for")]
    public static partial IGenericMessage CapacityInvalid(ILogger<T> logger, int capacity);

    /// <summary>The failure of the run that a component ended, with the words of what failed. Logged at Debug: the words can quote what the run was given. <see cref="ComponentFailedWith"/> is the Error line.</summary>
    [MessageLogging(EventId = 20903, Level = LogLevel.Debug, AutoMapSeverity = false, Severity = MessageSeverity.Error,
        Message = "Flow component '{component}' failed: {reason}", ClientMessage = "Component '{component}' failed")]
    public static partial IGenericMessage ComponentFailed(ILogger<T> logger, string component, string? reason);

    /// <summary>Logs a component that ended the run with a failure, by the code of what failed.</summary>
    [MessageLogging(EventId = 20918, Level = LogLevel.Error,
        Message = "Flow component '{component}' failed with {code}", ClientMessage = "Component '{component}' failed with {code}")]
    public static partial IGenericMessage ComponentFailedWith(ILogger<T> logger, string component, string code);

    /// <summary>Logs a component that threw instead of returning a failure. The exception's message is not in it: whatever threw wrote it, and it can quote what the run was given.</summary>
    [MessageLogging(EventId = 20904, Level = LogLevel.Error,
        Message = "Flow component '{component}' threw {exceptionType}", ClientMessage = "Component '{component}' failed with {exceptionType}")]
    public static partial IGenericMessage ComponentThrew(ILogger<T> logger, string component, string exceptionType);

    /// <summary>Logs where a component threw. A stack trace holds no data.</summary>
    [MessageLogging(EventId = 20924, Level = LogLevel.Error,
        Message = "Flow component '{component}' threw {exceptionType} at {stack}", ClientMessage = "Component '{component}' failed with {exceptionType}")]
    public static partial IGenericMessage ComponentThrewAt(ILogger<T> logger, string component, string exceptionType, string stack);

    /// <summary>What a component threw, with the exception's message. Logged at Debug, so a host can leave it out.</summary>
    [MessageLogging(EventId = 20929, Level = LogLevel.Debug, AutoMapSeverity = false, Severity = MessageSeverity.Error,
        Message = "Flow component '{component}' threw {exceptionType}: {reason}", ClientMessage = "Component '{component}' failed with {exceptionType}")]
    public static partial IGenericMessage ComponentThrewSaying(ILogger<T> logger, string component, string exceptionType, string reason);

    /// <summary>
    /// Logs a run that was cancelled. A cancel is not a failure (FDW-6065): the flow returns a cancelled result carrying this band 1 line. It was FLOW-20905, a
    /// Warning a failed result carried.
    /// </summary>
    [MessageLogging(EventId = 11017, Level = LogLevel.Information,
        Message = "The flow run was cancelled", ClientMessage = "The flow run was cancelled")]
    public static partial IGenericMessage RunCancelled(ILogger<T> logger);

    /// <summary>Logs rows a component left unread when it finished, which were read and discarded so no writer waits forever.</summary>
    [MessageLogging(EventId = 20906, Level = LogLevel.Warning,
        Message = "Flow component '{component}' finished without reading input '{input}'; {rows} rows were discarded", ClientMessage = "Flow component '{component}' finished without reading input '{input}'; {rows} rows were discarded")]
    public static partial IGenericMessage InputNotConsumed(ILogger<T> logger, string component, string input, long rows);

    /// <summary>Logs a mapped field that the incoming row does not have.</summary>
    [MessageLogging(EventId = 20907, Level = LogLevel.Error,
        Message = "Flow component '{component}' maps field '{field}' on its input '{input}' but the incoming row has no such field", ClientMessage = "Flow component '{component}' maps field '{field}' on its input '{input}' but the incoming row has no such field")]
    public static partial IGenericMessage FieldMissing(ILogger<T> logger, string component, string input, string field);

    /// <summary>Logs a row that matched no output of a split that states it fails on an unmatched row.</summary>
    [MessageLogging(EventId = 20908, Level = LogLevel.Error,
        Message = "Flow component '{component}' received a row that matches none of its outputs and it is set to fail on an unmatched row", ClientMessage = "Flow component '{component}' received a row that matches none of its outputs and it is set to fail on an unmatched row")]
    public static partial IGenericMessage RowMatchedNoOutput(ILogger<T> logger, string component);

    /// <summary>Logs the end of a successful run.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information,
        Message = "Flow run finished: {links} links moved {rows} rows in {elapsedMs} ms")]
    public static partial IGenericMessage RunFinished(ILogger<T> logger, int links, long rows, long elapsedMs);

    /// <summary>Logs a component that was built with a setting it cannot run with.</summary>
    [MessageLogging(EventId = 20910, Level = LogLevel.Error,
        Message = "Flow component '{component}' is not usable: {reason}", ClientMessage = "Flow component '{component}' is not usable")]
    public static partial IGenericMessage ComponentInvalid(ILogger<T> logger, string component, string reason);

    /// <summary>Logs a filter expression that cannot be read.</summary>
    [MessageLogging(EventId = 20911, Level = LogLevel.Error,
        Message = "Flow filter '{expression}' cannot be read: {reason}", ClientMessage = "A flow filter cannot be read")]
    public static partial IGenericMessage FilterInvalid(ILogger<T> logger, string expression, string? reason);

    /// <summary>Logs a component that was cancelled because another component failed or the caller cancelled the run.</summary>
    [MessageLogging(EventId = 11018, Level = LogLevel.Information,
        Message = "Flow component '{component}' was cancelled")]
    public static partial IGenericMessage ComponentCancelled(ILogger<T> logger, Exception exception, string component);

    /// <summary>Logs the release of a finished component's inputs being cancelled with the run.</summary>
    [MessageLogging(EventId = 11019, Level = LogLevel.Trace,
        Message = "Flow component '{component}' stopped releasing its inputs because the run was cancelled")]
    public static partial IGenericMessage ReleaseCancelled(ILogger<T> logger, Exception exception, string component);

    /// <summary>Logs a joined or brought-across field whose name is already taken in the output row.</summary>
    [MessageLogging(EventId = 20914, Level = LogLevel.Error,
        Message = "Flow component '{component}' would write field '{field}' twice in one output row; give the right-hand fields a prefix or the brought columns another name", ClientMessage = "Flow component '{component}' would write field '{field}' twice in one output row; give the right-hand fields a prefix or the brought columns another name")]
    public static partial IGenericMessage FieldCollision(ILogger<T> logger, string component, string field);

    /// <summary>Logs a lookup whose reference input has two rows for one key.</summary>
    [MessageLogging(EventId = 20915, Level = LogLevel.Error,
        Message = "Flow component '{component}' found more than one reference row for the key {key}; a lookup needs one row per key", ClientMessage = "Flow component '{component}' found more than one reference row for the key {key}; a lookup needs one row per key")]
    public static partial IGenericMessage DuplicateReferenceKey(ILogger<T> logger, string component, string key);

    /// <summary>Logs a row that has no match in a lookup's reference and the lookup is set to fail on it.</summary>
    [MessageLogging(EventId = 20916, Level = LogLevel.Error,
        Message = "Flow component '{component}' found no reference row for key {key} and it is set to fail on an unmatched row", ClientMessage = "Flow component '{component}' found no reference row for key {key} and it is set to fail on an unmatched row")]
    public static partial IGenericMessage LookupNoMatch(ILogger<T> logger, string component, string key);

    /// <summary>Logs a cross apply over a text value that no delimiter was stated for.</summary>
    [MessageLogging(EventId = 20917, Level = LogLevel.Error,
        Message = "Flow component '{component}' found text in field '{field}' and no delimiter was stated to split it; state one or give it a list", ClientMessage = "Flow component '{component}' found text in field '{field}' and no delimiter was stated to split it; state one or give it a list")]
    public static partial IGenericMessage TextNeedsDelimiter(ILogger<T> logger, string component, string field);

    /// <summary>Logs a step that sets or reads a variable nobody declared.</summary>
    [MessageLogging(EventId = 20919, Level = LogLevel.Error,
        Message = "Flow step '{step}' uses variable '{variable}' which is not declared in scope", ClientMessage = "Flow step '{step}' uses variable '{variable}' which is not declared in scope")]
    public static partial IGenericMessage VariableNotDeclared(ILogger<T> logger, string step, string variable);

    /// <summary>Logs a step that sets a parameter the pipeline declared read-only.</summary>
    [MessageLogging(EventId = 20935, Level = LogLevel.Error,
        Message = "Flow step '{step}' sets '{variable}', which is a read-only parameter; no step may change it", ClientMessage = "Flow step '{step}' sets '{variable}', which is a read-only parameter; no step may change it")]
    public static partial IGenericMessage VariableReadOnly(ILogger<T> logger, string step, string variable);

    /// <summary>Logs a loop that ran past the iteration limit it was given.</summary>
    [MessageLogging(EventId = 20920, Level = LogLevel.Error,
        Message = "Flow step '{step}' did not finish within its limit of {maximum} iterations", ClientMessage = "Flow step '{step}' did not finish within its limit of {maximum} iterations")]
    public static partial IGenericMessage LoopLimitExceeded(ILogger<T> logger, string step, int maximum);

    /// <summary>Logs a loop whose list variable does not hold a list.</summary>
    [MessageLogging(EventId = 20921, Level = LogLevel.Error,
        Message = "Flow step '{step}' loops over variable '{variable}' which does not hold a list", ClientMessage = "Flow step '{step}' loops over variable '{variable}' which does not hold a list")]
    public static partial IGenericMessage LoopNeedsList(ILogger<T> logger, string step, string variable);

    /// <summary>Logs a loop that works through its list in batches (FDW-3086).</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "Flow step '{step}' works through the {items} items of variable '{variable}' in batches of {batchSize}")]
    public static partial IGenericMessage LoopBatched(ILogger<T> logger, string step, string variable, int items, int batchSize);

    /// <summary>Logs an Execute Pipeline step in a run that cannot start pipelines.</summary>
    [MessageLogging(EventId = 20922, Level = LogLevel.Error,
        Message = "Flow step '{step}' starts pipeline '{pipeline}' but the run has no {missing}, so there is nothing to start it under", ClientMessage = "Flow step '{step}' starts pipeline '{pipeline}' but the run has no {missing}, so there is nothing to start it under")]
    public static partial IGenericMessage ExecuteUnavailable(ILogger<T> logger, string step, string pipeline, string missing);

    /// <summary>Logs a started pipeline that failed and the step is set to fail on it.</summary>
    [MessageLogging(EventId = 20923, Level = LogLevel.Error,
        Message = "Flow step '{step}' started pipeline '{pipeline}' and it did not succeed", ClientMessage = "Flow step '{step}' started pipeline '{pipeline}' and it did not succeed")]
    public static partial IGenericMessage ChildPipelineFailed(ILogger<T> logger, string step, string pipeline);

    /// <summary>Logs a step that ran.</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information,
        Message = "Flow step '{step}' finished")]
    public static partial IGenericMessage StepFinished(ILogger<T> logger, string step);

    /// <summary>Logs a source whose read of a page of rows failed.</summary>
    [MessageLogging(EventId = 70925, Level = LogLevel.Error,
        Message = "Flow source '{component}' could not read rows (skipping {skipped}): {reason}", ClientMessage = "Flow source '{component}' could not read rows (skipping {skipped})")]
    public static partial IGenericMessage SourceReadFailed(ILogger<T> logger, string component, int skipped, string? reason);

    /// <summary>Logs a source whose rows could not be opened for reading in a stable order (FDW-4911).</summary>
    [MessageLogging(EventId = 70933, Level = LogLevel.Error,
        Message = "Flow source '{component}' could not open its rows: {reason}", ClientMessage = "Component '{component}' could not open its source")]
    public static partial IGenericMessage SourceOpenFailed(ILogger<T> logger, string component, string? reason);

    /// <summary>Logs a source whose read failed part way, after some rows went out (FDW-4911).</summary>
    [MessageLogging(EventId = 70934, Level = LogLevel.Error,
        Message = "Flow source '{component}' failed after {rows} rows: {reason}", ClientMessage = "Component '{component}' failed to read after {rows} row(s)")]
    public static partial IGenericMessage SourceRecordFailed(ILogger<T> logger, string component, int rows, string? reason);

    /// <summary>Logs a source whose read succeeded and returned no row set.</summary>
    [MessageLogging(EventId = 20926, Level = LogLevel.Error,
        Message = "Flow source '{component}' read succeeded but returned no row set", ClientMessage = "Flow source '{component}' read succeeded but returned no row set")]
    public static partial IGenericMessage SourceReturnedNothing(ILogger<T> logger, string component);

    /// <summary>Logs a destination whose load of a batch failed.</summary>
    [MessageLogging(EventId = 70927, Level = LogLevel.Error,
        Message = "Flow destination '{component}' could not load a batch of {rows} rows: {reason}", ClientMessage = "Component '{component}' failed to load")]
    public static partial IGenericMessage DestinationLoadFailed(ILogger<T> logger, string component, int rows, string? reason);

    /// <summary>Logs a destination whose truncate before the first batch failed.</summary>
    [MessageLogging(EventId = 70928, Level = LogLevel.Error,
        Message = "Flow destination '{component}' could not truncate its target before the first batch: {reason}", ClientMessage = "Component '{component}' failed to empty its destination")]
    public static partial IGenericMessage DestinationTruncateFailed(ILogger<T> logger, string component, string? reason);

    /// <summary>Logs a destination that received rows in a test run and wrote none (FDW-1665).</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Information,
        Message = "Flow destination '{component}' is in a test run: {rows} row(s) received, none written")]
    public static partial IGenericMessage DestinationSkippedWrites(ILogger<T> logger, string component, int rows);

    /// <summary>Logs a step with an outside effect that a test run did not run (FDW-1665).</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Information,
        Message = "Step '{step}' ({kind}) has an outside effect and was skipped in a test run")]
    public static partial IGenericMessage StepSkippedInTestRun(ILogger<T> logger, string step, string kind);

    /// <summary>Logs a file of a list of files whose fields are not those of the first file (FDW-3089).</summary>
    [MessageLogging(EventId = 20939, Level = LogLevel.Error,
        Message = "Flow source '{component}' reads a list of files as one stream, and '{file}' has different fields from the first file '{firstFile}': {difference}", ClientMessage = "Flow source '{component}' reads a list of files as one stream, and '{file}' has different fields from the first file '{firstFile}': {difference}")]
    public static partial IGenericMessage SourceFilesDiffer(ILogger<T> logger, string component, string file, string firstFile, string difference);

    /// <summary>Logs a destination that finished loading.</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Information,
        Message = "Flow destination '{component}' loaded {rows} rows")]
    public static partial IGenericMessage DestinationLoaded(ILogger<T> logger, string component, int rows);

    /// <summary>Logs a stage that rejected rows in a component with no error output to take them.</summary>
    [MessageLogging(EventId = 20936, Level = LogLevel.Error,
        Message = "Flow component '{component}' rejected {rows} rows and has no error output to take them; the first was rejected because: {reason}", ClientMessage = "Flow component '{component}' rejected {rows} rows and has no error output to take them")]
    public static partial IGenericMessage StageRejectedRows(ILogger<T> logger, string component, int rows, string reason);

    /// <summary>Logs a Set variable step with a calculation whose input text names something the run does not have.</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Error,
        Message = "Flow step '{step}' cannot read its input: {reason}", ClientMessage = "Flow step '{step}' cannot read its input")]
    public static partial IGenericMessage CalculateInputUnreadable(ILogger<T> logger, string step, string? reason);

    /// <summary>Logs a Set variable step that names a transformation the platform does not have.</summary>
    [MessageLogging(EventId = 30000, Level = LogLevel.Error,
        Message = "Flow step '{step}' applies the transformation '{transformation}', which is not a registered field transformation", ClientMessage = "Flow step '{step}' applies the transformation '{transformation}', which is not a registered field transformation")]
    public static partial IGenericMessage CalculateTransformationUnknown(ILogger<T> logger, string step, string transformation);

    /// <summary>Logs a Set variable step with a calculation that leaves out parameters its transformation requires.</summary>
    [MessageLogging(EventId = 20000, Level = LogLevel.Error,
        Message = "Flow step '{step}' applies the transformation '{transformation}' without its required parameters [{missing}]", ClientMessage = "Flow step '{step}' applies the transformation '{transformation}' without its required parameters [{missing}]")]
    public static partial IGenericMessage CalculateParametersMissing(ILogger<T> logger, string step, string transformation, string missing);

    /// <summary>Logs a transformation of a Set variable step that failed.</summary>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error,
        Message = "Flow step '{step}' failed applying the transformation '{transformation}': {reason}", ClientMessage = "Flow step '{step}' failed applying the transformation '{transformation}'")]
    public static partial IGenericMessage CalculateFailed(ILogger<T> logger, string step, string transformation, string? reason);

    /// <summary>Logs that the live view began to follow a pipeline run (FDW-3382).</summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Information,
        Message = "The live view follows pipeline run {executionId}")]
    public static partial IGenericMessage LiveRunOpened(ILogger<T> logger, Guid executionId);

    /// <summary>Logs that the live view stopped following a pipeline run (FDW-3382).</summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Information,
        Message = "The live view no longer follows pipeline run {executionId}")]
    public static partial IGenericMessage LiveRunClosed(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a SQL script that names a token the run has no value for.</summary>
    [MessageLogging(EventId = 21000, Level = LogLevel.Error,
        Message = "'{owner}' names $({name}) in its script, which this run has no value for; the script did not run", ClientMessage = "'{owner}' names $({name}) in its script, which this run has no value for; the script did not run")]
    public static partial IGenericMessage ScriptTokenNotGiven(ILogger<T> logger, string owner, string name);

    /// <summary>Logs a row a component refused because a mapping could not be applied to it: a required value missing, a transformation or a conversion that failed.</summary>
    [MessageLogging(EventId = 21002, Level = LogLevel.Error,
        Message = "Flow component '{component}' refused a row on its input '{input}': {reason}", ClientMessage = "Flow component '{component}' refused a row on its input '{input}'")]
    public static partial IGenericMessage MappingRefused(ILogger<T> logger, string component, string input, string reason);

    /// <summary>Logs a SQL script whose token has a value that is not a name; the value is not written, it may be SQL.</summary>
    [MessageLogging(EventId = 21001, Level = LogLevel.Error,
        Message = "'{owner}' names $({name}) in its script, whose value is not a name; a token takes letters, digits, underscore and dot only (a value belongs in a named parameter such as @Year), and the script did not run", ClientMessage = "'{owner}' names $({name}) in its script, whose value is not a name; a token takes letters, digits, underscore and dot only (a value belongs in a named parameter such as @Year), and the script did not run")]
    public static partial IGenericMessage ScriptTokenNotAName(ILogger<T> logger, string owner, string name);

    /// <summary>A decision's output (a condition's true or false, a switch's outcome) that no line leaves (FDW-6134).</summary>
    [MessageLogging(EventId = 20943, Level = LogLevel.Error,
        Message = "The output '{output}' of the {kind} '{component}' has no line leaving it, so what it decides leads nowhere; draw a line from it or take the component out", ClientMessage = "The output '{output}' of the {kind} '{component}' has no line leaving it, so what it decides leads nowhere; draw a line from it or take the component out")]
    public static partial IGenericMessage ComponentOutputUnused(ILogger<T> logger, string component, string kind, string output);

    /// <summary>A gate no line feeds, or one a line that is not a decision's output feeds (FDW-6134).</summary>
    [MessageLogging(EventId = 20944, Level = LogLevel.Error,
        Message = "The gate '{component}' is not fed: {reason}; a gate's input lines come from the outputs of conditions, switches and other gates", ClientMessage = "The gate '{component}' is not fed; a gate's input lines come from the outputs of conditions, switches and other gates")]
    public static partial IGenericMessage GateInputUnfed(ILogger<T> logger, string component, string reason);

    /// <summary>A gate whose logic is not one of GateLogics or whose number of input lines the logic does not take (FDW-6134).</summary>
    [MessageLogging(EventId = 20945, Level = LogLevel.Error,
        Message = "The gate '{component}' states the logic '{logic}', which {reason}", ClientMessage = "The gate '{component}' states a logic that is not valid")]
    public static partial IGenericMessage GateLogicInvalid(ILogger<T> logger, string component, string logic, string reason);

    /// <summary>A switch whose outcomes are missing, repeated or not names an output can have (FDW-6134).</summary>
    [MessageLogging(EventId = 20946, Level = LogLevel.Error,
        Message = "The switch '{component}' does not state its outcomes soundly: {reason}", ClientMessage = "The switch '{component}' does not state its outcomes soundly")]
    public static partial IGenericMessage SwitchOutcomeMissing(ILogger<T> logger, string component, string reason);

    /// <summary>Decisions whose lines lead back to themselves (FDW-6134).</summary>
    [MessageLogging(EventId = 20947, Level = LogLevel.Error,
        Message = "The decisions {components} feed one another in a circle, so none could be judged first", ClientMessage = "The decisions {components} feed one another in a circle, so none could be judged first")]
    public static partial IGenericMessage DecisionCycle(ILogger<T> logger, string components);

    /// <summary>A loop whose testOutput does not name a decision inside the loop (FDW-6134).</summary>
    [MessageLogging(EventId = 20948, Level = LogLevel.Error,
        Message = "The loop '{component}' takes '{test}' as its test, which {reason}", ClientMessage = "The loop '{component}' takes a test that is not a component output of its body")]
    public static partial IGenericMessage LoopTestNotInBody(ILogger<T> logger, string component, string test, string reason);

    /// <summary>A loop that states both a condition and a testOutput, or neither (FDW-6134).</summary>
    [MessageLogging(EventId = 20949, Level = LogLevel.Error,
        Message = "The loop '{component}' must state its test exactly once, as a condition or as a testOutput, and it states {stated}", ClientMessage = "The loop '{component}' must state its test exactly once, as a condition or as a testOutput, and it states {stated}")]
    public static partial IGenericMessage LoopTestAmbiguous(ILogger<T> logger, string component, string stated);

    /// <summary>A component that ran no step because none of the lines that lead to it fired (FDW-6134).</summary>
    [MessageLogging(EventId = 21036, Level = LogLevel.Information,
        Message = "Component '{component}' was skipped: none of the decision outputs that lead to it fired")]
    public static partial IGenericMessage ComponentSkippedNoSignal(ILogger<T> logger, string component);

    /// <summary>A switch met a value no outcome names and does not say otherwise (FDW-6134).</summary>
    [MessageLogging(EventId = 21037, Level = LogLevel.Error,
        Message = "The switch '{component}' met the value '{value}', which none of its outcomes names, and it has no otherwise", ClientMessage = "The switch '{component}' met a value which none of its outcomes names, and it has no otherwise")]
    public static partial IGenericMessage SwitchOutcomeUnmatched(ILogger<T> logger, string component, string value);

    /// <summary>A switch whose variable is not in scope when it runs (FDW-6134).</summary>
    [MessageLogging(EventId = 21038, Level = LogLevel.Error,
        Message = "The switch '{component}' reads the variable '{variable}', which has no value in scope", ClientMessage = "The switch '{component}' reads the variable '{variable}', which has no value in scope")]
    public static partial IGenericMessage SwitchVariableMissing(ILogger<T> logger, string component, string variable);

    /// <summary>A gate whose input lines its logic does not take, found when the graph is built (FDW-6134).</summary>
    [MessageLogging(EventId = 21039, Level = LogLevel.Error,
        Message = "The gate '{component}' has {count} input lines, which its logic '{logic}' does not take", ClientMessage = "The gate '{component}' has {count} input lines, which its logic '{logic}' does not take")]
    public static partial IGenericMessage GateInputCountInvalid(ILogger<T> logger, string component, int count, string logic);

    /// <summary>An Execute pipeline step whose variable names a pipeline that is not on the list the step states (FDW-6135).</summary>
    [MessageLogging(EventId = 21047, Level = LogLevel.Error,
        Message = "Step '{step}' was told to start '{pipeline}', which is not one of the pipelines it may start ({targets}), so nothing was started", ClientMessage = "Step '{step}' was told to start '{pipeline}', which is not one of the pipelines it may start ({targets}), so nothing was started")]
    public static partial IGenericMessage ExecutePipelineTargetNotListed(ILogger<T> logger, string step, string pipeline, string targets);

    /// <summary>An Execute pipeline step whose variable has no value when it runs (FDW-6135).</summary>
    [MessageLogging(EventId = 21048, Level = LogLevel.Error,
        Message = "Step '{step}' starts the pipeline the variable '{variable}' names, and the variable has no value, so nothing was started", ClientMessage = "Step '{step}' starts the pipeline the variable '{variable}' names, and the variable has no value, so nothing was started")]
    public static partial IGenericMessage ExecutePipelineTargetVariableMissing(ILogger<T> logger, string step, string variable);

    /// <summary>An Execute pipeline component that states both a pipeline and a targetVariable, or neither (FDW-6135).</summary>
    [MessageLogging(EventId = 21049, Level = LogLevel.Error,
        Message = "The Execute pipeline component '{component}' must state the pipeline to start exactly once, as a pipeline or as a targetVariable, and it states {stated}", ClientMessage = "The Execute pipeline component '{component}' must state the pipeline to start exactly once, as a pipeline or as a targetVariable, and it states {stated}")]
    public static partial IGenericMessage ExecutePipelineTargetAmbiguous(ILogger<T> logger, string component, string stated);

    /// <summary>An Execute pipeline component that names its pipeline by a variable and does not state the pipelines it may start (FDW-6135).</summary>
    [MessageLogging(EventId = 21052, Level = LogLevel.Error,
        Message = "The Execute pipeline component '{component}' starts the pipeline a variable names and states no targets, so it does not say which pipelines it may start", ClientMessage = "The Execute pipeline component '{component}' starts the pipeline a variable names and states no targets, so it does not say which pipelines it may start")]
    public static partial IGenericMessage ExecutePipelineTargetsMissing(ILogger<T> logger, string component);

    /// <summary>A Send step whose notification could not be sent (FDW-6138): the step fails.</summary>
    [MessageLogging(EventId = 21055, Level = LogLevel.Error,
        Message = "Step '{step}' could not send through the notification rule '{rule}': {reason}", ClientMessage = "Step '{step}' could not send through the notification rule '{rule}'")]
    public static partial IGenericMessage NotificationSendFailed(ILogger<T> logger, string step, string rule, string? reason);

    /// <summary>A Send step or component that names a payload type that is none of NotificationPayloadTypes (FDW-6138).</summary>
    [MessageLogging(EventId = 21056, Level = LogLevel.Error,
        Message = "The Send component '{component}' names the payload type '{payloadType}', which is not a payload type", ClientMessage = "The Send component '{component}' names the payload type '{payloadType}', which is not a payload type")]
    public static partial IGenericMessage NotificationPayloadTypeUnknown(ILogger<T> logger, string component, string payloadType);

    /// <summary>A Send component that states a payload field its payload type does not declare (FDW-6138).</summary>
    [MessageLogging(EventId = 21057, Level = LogLevel.Error,
        Message = "The Send component '{component}' states the payload field '{field}', which the payload type '{payloadType}' does not declare", ClientMessage = "The Send component '{component}' states the payload field '{field}', which the payload type '{payloadType}' does not declare")]
    public static partial IGenericMessage NotificationPayloadFieldUnknown(ILogger<T> logger, string component, string field, string payloadType);

    /// <summary>A Send component that leaves out a payload field its payload type requires (FDW-6138).</summary>
    [MessageLogging(EventId = 21058, Level = LogLevel.Error,
        Message = "The Send component '{component}' does not state the payload field '{field}', which the payload type '{payloadType}' requires", ClientMessage = "The Send component '{component}' does not state the payload field '{field}', which the payload type '{payloadType}' requires")]
    public static partial IGenericMessage NotificationPayloadFieldMissing(ILogger<T> logger, string component, string field, string payloadType);

    /// <summary>A Send component that states payload fields and no payload type (FDW-6138).</summary>
    [MessageLogging(EventId = 21059, Level = LogLevel.Error,
        Message = "The Send component '{component}' states payload fields and no payload type, so it does not say what they are the fields of", ClientMessage = "The Send component '{component}' states payload fields and no payload type, so it does not say what they are the fields of")]
    public static partial IGenericMessage NotificationFieldsNeedAType(ILogger<T> logger, string component);

    /// <summary>A Send step whose words or fields name a variable that has no value when it runs (FDW-6138).</summary>
    [MessageLogging(EventId = 21045, Level = LogLevel.Error,
        Message = "Step '{step}' could not make its words or its payload from the variables: {reason}, so nothing was sent", ClientMessage = "Step '{step}' could not make its words or its payload from the variables, so nothing was sent")]
    public static partial IGenericMessage SendTextNotRendered(ILogger<T> logger, string step, string reason);

    /// <summary>
    /// Logs a stage whose record was still open when its level's flow ended (FDW-9639): its end was not recorded when the stage ended, so the end of the flow
    /// completes it, with the flow's end as its own.
    /// </summary>
    /// <remarks>
    /// Why Warning: the run is not failed and nothing is lost, but the record's end time is the flow's and not the stage's, which a person reading the record
    /// must know; a stage's end is told by the executor that runs it, so a record left open means an executor that did not tell it.
    /// </remarks>
    /// <param name="logger">The logger.</param>
    /// <param name="stage">The stage's record name: "Stage 1", "No stage".</param>
    /// <param name="record">The id of the stage's record.</param>
    /// <param name="stop">Why the flow was stopped, which decides how the record ends: None, Cancelled or HostStopped (FDW-3880).</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 99641, Level = LogLevel.Warning,
        Message = "The record of '{stage}' ({record}) was still open at the end of its flow; it is ended now as the stop '{stop}' says, with the flow's end as its end", ClientMessage = "The record of '{stage}' ({record}) was still open at the end of its flow; it is ended now as the stop '{stop}' says, with the flow's end as its end")]
    public static partial IGenericMessage StageClosedAtFlowEnd(ILogger<T> logger, string stage, Guid record, string stop);

    /// <summary>Error: a filter needs an expression; an empty expression is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "A filter needs an expression, and the expression given is empty", ClientMessage = "A filter needs an expression, and the expression given is empty")]
    public static partial IGenericMessage FilterExpressionRequired(ILogger<T> logger);
}
