using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>
/// The moves file of the refresh mode (FDW-6097): the messages and named result codes that were renumbered, one row each, made by
/// <c>public/tools/analyzers/moves_from_table.py</c> from <c>RESULTCODE-RENUMBERING.tsv</c>.
/// </summary>
/// <remarks>
/// <c>{ "schemaVersion": 1, "moves": [ { "kind": "message", "assembly", "type", "member", "old", "new", "reason" }, { "kind": "namedCode", "assembly", "type", "option", "old", "new", "reason" } ] }</c>.
/// A row may also carry a <c>documentationId</c>, which then names the message. A file that is not exactly this is refused with the reason, and none of it is read on.
/// </remarks>
public sealed class MovesFile
{
    private const int SchemaVersion = 1;

    private MovesFile(IReadOnlyList<MoveRow> rows)
    {
        Rows = rows;
    }

    /// <summary>Gets the rows, in the order of the file.</summary>
    public IReadOnlyList<MoveRow> Rows { get; }

    /// <summary>Reads the text of a moves file.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The file, or the reason it is refused.</returns>
    public static (MovesFile? File, string? Refusal) Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return Read(document.RootElement);
        }
        catch (JsonException exception)
        {
            return (null, "the moves file is not JSON: " + exception.Message);
        }
    }

    private static (MovesFile? File, string? Refusal) Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schemaVersion", out var version) ||
            !version.TryGetInt32(out var number) ||
            number != SchemaVersion)
        {
            return (null, "the moves file needs a schemaVersion of " + SchemaVersion.ToString(CultureInfo.InvariantCulture));
        }

        if (!root.TryGetProperty("moves", out var moves) || moves.ValueKind != JsonValueKind.Array)
        {
            return (null, "the moves file has no 'moves' array");
        }

        if (moves.GetArrayLength() == 0)
        {
            return (null, "the moves file holds no rows");
        }

        var rows = new List<MoveRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in moves.EnumerateArray())
        {
            var (row, refusal) = ReadRow(element, rows.Count + 1);
            if (row is null)
            {
                return (null, refusal);
            }

            if (!seen.Add(row.Kind + "|" + row.Assembly + "|" + row.Describe()))
            {
                return (null, "row " + (rows.Count + 1).ToString(CultureInfo.InvariantCulture) + " (" + row.Describe() + ") is in the file twice");
            }

            rows.Add(row);
        }

        return (new MovesFile(rows), null);
    }

    private static (MoveRow? Row, string? Refusal) ReadRow(JsonElement element, int position)
    {
        var where = "row " + position.ToString(CultureInfo.InvariantCulture);
        if (element.ValueKind != JsonValueKind.Object)
        {
            return (null, where + " is not an object");
        }

        if (Text(element, "kind") switch { "message" => MoveKind.Message, "namedCode" => MoveKind.NamedCode, _ => (MoveKind?)null } is not { } kind)
        {
            return (null, where + ": the field 'kind' must be message or namedCode");
        }

        var key = kind == MoveKind.Message ? "member" : "option";
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in new[] { "assembly", "type", key, "reason" })
        {
            if (Text(element, name) is not { } value)
            {
                return (null, where + ": the field '" + name + "' is missing or empty");
            }

            texts[name] = value;
        }

        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in new[] { "old", "new" })
        {
            if (!element.TryGetProperty(name, out var value) || !value.TryGetInt32(out var number) || number <= 0)
            {
                return (null, where + ": the field '" + name + "' is missing or not a positive whole number");
            }

            numbers[name] = number;
        }

        var row = new MoveRow(
            kind,
            texts["assembly"],
            texts["type"],
            kind == MoveKind.Message ? texts[key] : null,
            kind == MoveKind.NamedCode ? texts[key] : null,
            Text(element, "documentationId"),
            numbers["old"],
            numbers["new"],
            texts["reason"]);
        return row.Old == row.New ? (null, where + " (" + row.Describe() + ") moves a number to itself") : (row, null);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
