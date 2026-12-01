namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>The domain every evaluation belongs to (FDW-3948): the name the domain provider writes an evaluation under.</summary>
public static class EvaluationDomain
{
    /// <summary>The domain name; it is the container the evaluation provider is registered over.</summary>
    public const string Name = "Evaluation";
}
