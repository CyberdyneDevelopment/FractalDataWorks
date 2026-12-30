using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>A domain provider that selects members by the fields of their implementation rows (FDW-10475).</summary>
public interface IConfigurationImplementationRows
{
    /// <summary>The filter a domain query selects the members by whose current implementation row meets every condition.</summary>
    /// <param name="conditions">The conditions on the implementation row's fields.</param>
    /// <returns>The filter, or the failure that names the table and what it lacks.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Result<IFilterNode> ImplementationRows(IReadOnlyList<IFilterNode> conditions);
}
