using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging.Abstractions;
using RecordParser.Builders.Writer;

namespace Fdw.Data.RowSources.FixedWidth.Abstractions;

/// <summary>
/// Defines one fixed-width field: its name, position, width, and padding rules.
/// Built at runtime from the container field schema — RecordParser's writer <c>Map</c> overload
/// takes the same (startIndex, length, padding, paddingChar) tuple.
/// </summary>
/// <remarks>
/// <see cref="Padding"/> is RecordParser's own <see cref="RecordParser.Builders.Writer.Padding"/>
/// enum — the format options are exactly the underlying library's options, not a wrapper.
/// </remarks>
public sealed class FixedWidthField
{
    /// <summary>
    /// Gets or sets the field/column name (the dictionary key on the produced row).
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the zero-based start position of this field within the record line.
    /// </summary>
    public int StartIndex { get; set; }

    /// <summary>
    /// Gets or sets the fixed width (character count) of this field.
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// Gets or sets the padding alignment for this field (RecordParser's <see cref="Padding"/> enum).
    /// Default is <see cref="Padding.Right"/> (value left-aligned, padded on the right).
    /// </summary>
    public Padding Padding { get; set; } = Padding.Right;

    /// <summary>
    /// Gets or sets the character used to pad the field to its width. Default is space.
    /// </summary>
    public char PaddingChar { get; set; } = ' ';

    /// <summary>
    /// Builds the fields of a container from each field's <c>StartIndex</c> and <c>Length</c> metadata, in schema order.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <returns>The fields that state both; none when the container declares no fields.</returns>
    /// <remarks>A field without an offset or a width is left out; <see cref="Refusal"/> refuses its container.</remarks>
    public static List<FixedWidthField> FromContainer(IStorageContainer container)
    {
        var fields = new List<FixedWidthField>();
        foreach (var field in container.Schema?.Fields ?? [])
        {
            if (field.Metadata is { } meta && meta.TryGetValue("StartIndex", out var start) && meta.TryGetValue("Length", out var length))
            {
                fields.Add(new FixedWidthField
                {
                    Name = field.Name,
                    StartIndex = Convert.ToInt32(start, CultureInfo.InvariantCulture),
                    Length = Convert.ToInt32(length, CultureInfo.InvariantCulture),
                });
            }
        }

        return fields;
    }

    /// <summary>Returns why a container cannot be read or written as fixed width: no fields, or fields without an offset or a width.</summary>
    /// <param name="container">The container.</param>
    /// <param name="format">The format, for the message.</param>
    /// <returns>The reason, or null when every field has both.</returns>
    public static IGenericMessage? Refusal(IStorageContainer container, string format)
    {
        var declared = container.Schema?.Fields ?? [];
        if (declared.Count == 0)
            return RowSourceLog.FieldsNotDeclared(NullLogger.Instance, container.Name, format, "field with a StartIndex and a Length");

        var without = declared.Where(field => !Has(field, "StartIndex") || !Has(field, "Length")).Select(field => field.Name).ToList();
        return without.Count == 0
            ? null
            : RowSourceLog.FieldsWithoutLayout(NullLogger.Instance, container.Name, format, string.Join(", ", without));
    }

    private static bool Has(IField field, string key) =>
        field.Metadata is { } meta && meta.TryGetValue(key, out var value) && value is not null;
}
