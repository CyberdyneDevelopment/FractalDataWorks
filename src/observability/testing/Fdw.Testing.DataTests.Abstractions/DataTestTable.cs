using System.Collections.Generic;
using System.Linq;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>A Gherkin data table under a step: its rows of cells, the first row its header, as written (after Examples values are put in).</summary>
public sealed class DataTestTable
{
    /// <summary>Initializes a new instance of the <see cref="DataTestTable"/> class.</summary>
    /// <param name="rows">The rows, each a list of cell values.</param>
    public DataTestTable(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        Rows = rows;
    }

    /// <summary>Gets every row, the header first.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; }

    /// <summary>Gets the header row: the column names. Empty when the table has no rows.</summary>
    public IReadOnlyList<string> Header => Rows.Count > 0 ? Rows[0] : [];

    /// <summary>Gets the rows under the header.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Body => [.. Rows.Skip(1)];
}
