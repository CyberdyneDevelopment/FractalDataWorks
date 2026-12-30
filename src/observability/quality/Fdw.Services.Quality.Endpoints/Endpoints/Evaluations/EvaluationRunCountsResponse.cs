namespace Fdw.Services.Quality.Endpoints;

/// <summary>How the checks of data sets stand: each evaluation on each data set it is attached to is one.</summary>
public class EvaluationRunCountsResponse
{
    /// <summary>Gets or sets how many checks there are, those turned off too.</summary>
    public int Total { get; set; }

    /// <summary>Gets or sets how many passed their latest recorded run.</summary>
    public int Passing { get; set; }

    /// <summary>Gets or sets how many failed their latest recorded run.</summary>
    public int Failing { get; set; }
}
