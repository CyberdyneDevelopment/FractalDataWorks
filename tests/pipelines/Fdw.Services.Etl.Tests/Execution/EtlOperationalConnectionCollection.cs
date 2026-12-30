namespace Fdw.Services.Etl.Tests;

/// <summary>
/// Serializes the test classes that start the pipeline domain or its run services, whose phases and registrations hold process-wide state, with the features Reqnroll runs alone. The
/// collection is the one Reqnroll puts every feature tagged <c>@nonparallelizable</c> in (FDW-9704): xUnit runs the classes of one collection one after another and different
/// collections at the same time. A host's operational store is no longer process-wide: each class states its host's pipeline runs, as its PipelineRuns row would.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EtlOperationalConnectionCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "ReqnrollNonParallelizableFeatures";
}
