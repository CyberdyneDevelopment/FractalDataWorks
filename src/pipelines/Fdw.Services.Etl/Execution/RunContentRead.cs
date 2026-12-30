using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>The read of its pipeline a run is built from, once its content was judged; null when the build reads it.</summary>
/// <param name="Read">The read.</param>
internal sealed record RunContentRead(IPipelineImplementationConfiguration? Read);
