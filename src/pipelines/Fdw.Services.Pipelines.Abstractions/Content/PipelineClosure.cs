using System.Collections.Generic;

namespace Fdw.Services.Pipelines.Abstractions.Content;

/// <summary>A pipeline, everything it starts, and the transformations they run.</summary>
/// <param name="Content">The pipelines and transformations that were read, the pipeline itself first.</param>
/// <param name="CalledNames">The name of every pipeline a step starts, including a name no pipeline has.</param>
public sealed record PipelineClosure(IReadOnlyList<RunContentEntry> Content, IReadOnlyCollection<string> CalledNames);
