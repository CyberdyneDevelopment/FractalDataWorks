namespace Fdw.Services.Etl.Graphs;

/// <summary>A container a load stages its keys in, as a run with its values would write it (FDW-8482): beside the load's target.</summary>
/// <param name="DataSetName">The data set the component writes, when it writes one: the stage sits in its source's store and path.</param>
/// <param name="DataStoreName">The data store the component writes, when it names one.</param>
/// <param name="PathName">The path the component names in that store; null when it names none.</param>
/// <param name="StageContainer">The stage container.</param>
public sealed record PipelineStageUse(string? DataSetName, string? DataStoreName, string? PathName, string StageContainer);
