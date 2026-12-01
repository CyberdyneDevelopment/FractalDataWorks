using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What one data set kind scenario made and saw first, so later steps compare with it and the hook removes it.</summary>
internal sealed class DataSetKindState
{
    /// <summary>The data set the scenario created; null until it has.</summary>
    internal string? Name { get; set; }

    /// <summary>The second data store the scenario created, which the regions source is read from; null until it has.</summary>
    internal string? RegionsStore { get; set; }

    /// <summary>What the data set was when it was created; null until it was.</summary>
    internal DataSetSnapshot? First { get; set; }

    /// <summary>The first snapshot, or the failure that says the scenario compares before it created anything.</summary>
    internal DataSetSnapshot Created => First ?? throw new System.InvalidOperationException("The scenario compares the data set before it created one.");

    /// <summary>The identities a data set keeps across a move: its own, its first field's, its first source's and that source's mappings', and how long the field's history is.</summary>
    internal sealed record DataSetSnapshot(string Id, string FieldId, string SourceId, IReadOnlyList<string> MappingIds, int FieldVersions);
}
