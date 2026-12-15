namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// The control limits an HCL-LCL evaluation judges a value against (FDW-9501): the high and the low limit, each none when the source states none, and the mean and sigma
/// of the samples they were computed from, both none for limits that are stated.
/// </summary>
/// <param name="High">The high control limit; a value above it is outside.</param>
/// <param name="Low">The low control limit; a value below it is outside.</param>
/// <param name="Mean">The mean of the samples the limits were computed from.</param>
/// <param name="Sigma">The standard deviation of those samples.</param>
public sealed record ControlLimits(double? High, double? Low, double? Mean, double? Sigma);
