namespace Fdw.Operations.Clients.Models;

/// <summary>How the checks of data sets stand.</summary>
public sealed class EvaluationRunCountsPayload
{
    /// <summary>Gets or sets how many checks there are.</summary>
    public int Total { get; set; }

    /// <summary>Gets or sets how many passed their latest run.</summary>
    public int Passing { get; set; }

    /// <summary>Gets or sets how many failed their latest run.</summary>
    public int Failing { get; set; }
}
