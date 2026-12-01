namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Request naming an evaluation (FDW-3948): the route of the endpoints that act on one.</summary>
public sealed class EvaluationNameRequest
{
    /// <summary>Gets or sets the evaluation's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;
}
