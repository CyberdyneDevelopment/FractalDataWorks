using System.Collections.Generic;

namespace Fdw.Services.Data.Clients.Models;

/// <summary>
/// Represents a join between two sources in a DataSet.
/// </summary>
public sealed class DataSetJoinPayload
{
    /// <summary>Gets or sets the left source name.</summary>
    public string LeftSource { get; set; } = string.Empty;
    /// <summary>Gets or sets the right source name.</summary>
    public string RightSource { get; set; } = string.Empty;
    /// <summary>Gets or sets the join type (Inner, Left, Right, Full, Cross). Required: a join without one is refused, never taken as Inner (FDW-5099).</summary>
    public string JoinType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the pairs of fields the join matches, every one of which must match. A join type that matches columns states at least one
    /// pair; a Cross join states none (FDW-6808).
    /// </summary>
    public IList<DataSetJoinColumnPayload> Columns { get; set; } = [];
}
