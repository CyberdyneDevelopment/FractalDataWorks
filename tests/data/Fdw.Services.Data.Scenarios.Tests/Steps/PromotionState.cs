using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What one promotion scenario (FDW-8982, FDW-9165) made, so later steps use it and the hook removes it.</summary>
internal sealed class PromotionState
{
    /// <summary>The source workspace; null until the scenario made it.</summary>
    internal Workspace? Source { get; set; }

    /// <summary>The target workspace; null until the scenario made it.</summary>
    internal Workspace? Target { get; set; }

    /// <summary>The data set the scenario made and the source owns; null until it did.</summary>
    internal Made? DataSet { get; set; }

    /// <summary>The data store the scenario made and the source owns; null until it did.</summary>
    internal Made? Store { get; set; }

    /// <summary>The calculation the scenario made, by its id, which its delete route takes; null until it did (FDW-9475).</summary>
    internal Made? Calculation { get; set; }

    /// <summary>The data view the scenario made over <see cref="DataSet"/>; null until it did (FDW-9475).</summary>
    internal Made? View { get; set; }

    /// <summary>The data views the scenario made together (FDW-9475, scn4), each removed by the hook.</summary>
    internal System.Collections.Generic.List<Made> Views { get; } = [];

    /// <summary>The data sets the scenario made to delete, removed by the hook if its delete did not remove them (FDW-9475, scn4).</summary>
    internal System.Collections.Generic.List<Made> ToDelete { get; } = [];

    /// <summary>A workspace another person made, which that person removes; null until the scenario made it (FDW-9475).</summary>
    internal Workspace? Foreign { get; set; }

    /// <summary>The rows the data set answered before it was promoted, as canonical lines; null until the scenario read them.</summary>
    internal System.Collections.Generic.IReadOnlyList<string>? RowsBefore { get; set; }

    /// <summary>What the promotion moved; null until the scenario promoted.</summary>
    internal Made? Moved { get; set; }

    internal Workspace SourceMade => Source ?? throw new InvalidOperationException("The scenario uses the source workspace before it made one.");

    internal Workspace TargetMade => Target ?? throw new InvalidOperationException("The scenario uses the target workspace before it made one.");

    /// <summary>A workspace the scenario made.</summary>
    internal sealed record Workspace(string Name, Guid Id);

    /// <summary>A data set or data store the scenario made or promoted.</summary>
    internal sealed record Made(string Kind, string Name, Guid Id);
}
