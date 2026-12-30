using System.Collections.Generic;
using Fdw.Services.Etl.Graphs;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>What one scenario of a Read data options step's stored settings holds (FDW-6261).</summary>
internal sealed class ReadDataOptionsStepSettingsScenario
{
    /// <summary>Gets or sets the row as the table holds it, by column name.</summary>
    public Dictionary<string, object?> Row { get; set; } = [];

    /// <summary>Gets or sets the step the mapper made of the row.</summary>
    public PipelineComponentConfiguration? Step { get; set; }

    /// <summary>Gets or sets what the mapper writes of the step, by column name.</summary>
    public IReadOnlyDictionary<string, object?>? Written { get; set; }

    /// <summary>Gets or sets the columns of the table file.</summary>
    public IReadOnlyCollection<string> Columns { get; set; } = [];

    /// <summary>Gets or sets the stored settings of a step.</summary>
    public IReadOnlyCollection<string> Settings { get; set; } = [];
}
