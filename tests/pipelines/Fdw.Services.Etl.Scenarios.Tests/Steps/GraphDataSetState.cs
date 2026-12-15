namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What a Graph data set scenario (FDW-8269) keeps between its steps: the host's answer to a start it expects to be refused.</summary>
internal sealed class GraphDataSetState
{
    internal Answer? Start { get; set; }
}
