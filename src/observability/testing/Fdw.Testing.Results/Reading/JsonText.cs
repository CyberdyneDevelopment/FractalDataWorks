using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Fdw.Testing.Results.Reading;

/// <summary>Reads the text of a message's property, the one way the reader, its message kinds and its hook sources read one.</summary>
internal static class JsonText
{
    /// <summary>Reads a string property of an object.</summary>
    /// <param name="element">The element; anything but an object has no property.</param>
    /// <param name="property">The property's name.</param>
    /// <returns>Its text; none when the element is not an object, or the property is missing or not a string.</returns>
    public static string? Of(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Reads an object property of an object.</summary>
    /// <param name="element">The element.</param>
    /// <param name="property">The property's name.</param>
    /// <param name="child">The property's object, when it is one.</param>
    /// <returns>Whether the element has the property and it is an object.</returns>
    public static bool Child(JsonElement element, string property, out JsonElement child)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out child) && child.ValueKind == JsonValueKind.Object)
        {
            return true;
        }

        child = default;
        return false;
    }

    /// <summary>Reads the strings of an array property of an object.</summary>
    /// <param name="element">The element.</param>
    /// <param name="property">The property's name.</param>
    /// <returns>Its strings in order; none when it is missing or not an array.</returns>
    public static List<string> All(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var values) && values.ValueKind == JsonValueKind.Array
            ? [.. values.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString()!)]
            : [];
}
