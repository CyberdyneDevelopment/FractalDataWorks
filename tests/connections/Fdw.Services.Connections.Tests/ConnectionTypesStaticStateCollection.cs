namespace Fdw.Services.Connections.Tests;

/// <summary>
/// Tests that run <c>ConnectionTypes</c> Configure, Register and Initialize, or change what Register reads (<c>HealthMonitorRuns</c>), drive one static collection,
/// so they run alone and one at a time (FDW-9929).
/// </summary>
[CollectionDefinition(nameof(ConnectionTypesStaticStateCollection), DisableParallelization = true)]
public sealed class ConnectionTypesStaticStateCollection
{
}
