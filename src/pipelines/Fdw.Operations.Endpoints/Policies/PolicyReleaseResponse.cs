namespace Fdw.Operations.Endpoints.Policies;

/// <summary>What releasing a policy's holds did (FDW-9493).</summary>
public sealed class PolicyReleaseResponse
{
    /// <summary>Gets or sets how many open holds were released.</summary>
    public int Released { get; set; }
}
