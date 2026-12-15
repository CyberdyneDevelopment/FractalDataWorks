using Fdw.Operations.Abstractions.Execution;
using Fdw.Services.Buffering;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The record keeping of one pipeline run, in the run's DI scope (FDW-9639): the tracker the run's end reads, the writer the run's records are queued on and the
/// writers of the run (<see cref="BufferedRunWriters"/>) the run drains before anything at its end reads what they wrote.
/// </summary>
/// <param name="Tracker">The run's execution records, read at its end.</param>
/// <param name="Records">The writer of the run's records.</param>
/// <param name="Writers">The writers of the run's scope, drained before the run's end reads.</param>
internal sealed record RunRecording(IExecutionTracker Tracker, IPipelineRunRecords Records, BufferedRunWriters Writers);
