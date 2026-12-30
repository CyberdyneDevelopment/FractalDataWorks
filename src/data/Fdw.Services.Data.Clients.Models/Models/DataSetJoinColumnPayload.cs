namespace Fdw.Services.Data.Clients.Models;

/// <summary>
/// One pair of fields a join matches: a field of the join's left source and a field of its right source (FDW-6808).
/// </summary>
public sealed class DataSetJoinColumnPayload
{
    /// <summary>Gets or sets the field name on the join's left source.</summary>
    public string LeftField { get; set; } = string.Empty;

    /// <summary>Gets or sets the field name on the join's right source.</summary>
    public string RightField { get; set; } = string.Empty;
}
