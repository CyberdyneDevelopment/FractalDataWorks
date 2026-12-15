namespace Fdw.Services.Connections.Sql;

/// <summary>
/// A SQL dialect that can put the text values of a group of rows together in an order, which a gathered join needs.
/// </summary>
/// <remarks>Each engine writes the ordered text aggregate its own way. A query that gathers joined rows is refused for a dialect that does not implement this.</remarks>
public interface IGatheringDialect
{
    /// <summary>Gets the aggregate expression that puts one group's text values together, in order, with nothing between them.</summary>
    /// <param name="textColumn">The quoted, qualified column whose values are put together.</param>
    /// <param name="orderColumn">The quoted, qualified column the values are put in order by.</param>
    /// <returns>The expression, to be selected in a grouped statement.</returns>
    string GatheredText(string textColumn, string orderColumn);
}
