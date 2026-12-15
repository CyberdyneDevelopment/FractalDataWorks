namespace Fdw.Services.Buffering;

/// <summary>
/// The Run-scoped writers of one DI scope (FDW-9639): the run's owner drains them when the run's steps end, before the run's end reads what they wrote
/// and before the scope is disposed.
/// </summary>
public sealed class BufferedRunWriters : BufferedWriterSet
{
}
