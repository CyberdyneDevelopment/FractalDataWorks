using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What a converted data set scenario (FDW-8516) kept of the rows it read before the conversion, as canonical lines, so the rows after can be compared with them.</summary>
internal sealed class ConvertedRowsState
{
    /// <summary>The rows read before the conversion; null until the scenario read them.</summary>
    internal IReadOnlyList<string>? Before { get; set; }
}
