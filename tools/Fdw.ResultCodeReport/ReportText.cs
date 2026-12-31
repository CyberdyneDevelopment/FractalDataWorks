using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Fdw.ResultCodeReport;

/// <summary>Writes the rows of a report as the table a person reads and as the JSON the item carries (FDW-5777).</summary>
public static class ReportText
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The table: the members to be read first (a wider list, an implementation outside it, an outside implementer), then the rest.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The text.</returns>
    public static string Table(IReadOnlyList<ReportRow> rows)
    {
        var text = new StringBuilder();
        text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{rows.Count} interface and abstract member(s) that return a result"));
        text.AppendLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{rows.Count(row => row.MissingArgumentDeclaration)} of them declare a list and have an implementation that names a parameter the member does not name"));
        text.AppendLine(Section("WITHOUT A LIST", rows.Where(row => row.List is null)));
        text.AppendLine(Section("TO READ: wider than what is visible, an implementation outside the list, or a declaration of the arguments it returns the codes of missing", rows.Where(row => row.List is not null && (row.WiderThanVisible || row.NotInsideList.Count > 0 || row.MissingArgumentDeclaration))));
        text.AppendLine(Section("DECLARED, AND CONSISTENT WITH WHAT IS VISIBLE", rows.Where(row => row.List is not null && !row.WiderThanVisible && row.NotInsideList.Count == 0 && !row.MissingArgumentDeclaration)));
        return text.ToString();
    }

    /// <summary>The rows as JSON, indented.</summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The JSON text.</returns>
    public static string Json(IReadOnlyList<ReportRow> rows) => JsonSerializer.Serialize(rows, Indented);

    private static string Section(string title, IEnumerable<ReportRow> rows)
    {
        var text = new StringBuilder();
        var list = rows.ToList();
        text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"== {title} ({list.Count})"));
        foreach (var row in list)
        {
            text.AppendLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  [{row.Kind}] {row.Member}  ({row.Project})  {(row.List is { } declared ? "list: " + declared : "no list")}  implementations: {row.Implementations}  outside implementer possible: {(row.OutsideImplementerPossible ? "yes" : "no")}"));
            if (row.Reason is not null)
            {
                text.AppendLine("      reason: " + row.Reason);
            }

            if (row.MissingArgumentDeclaration)
            {
                text.AppendLine("      an implementation names a parameter in [ReturnsCodesOfArgument] and the member does not name it");
            }

            if (row.WiderThanVisible)
            {
                text.AppendLine("      the list holds codes that no visible implementation returns");
            }

            foreach (var outside in row.NotInsideList)
            {
                text.AppendLine("      not inside the list: " + outside);
            }
        }

        return text.ToString();
    }
}
