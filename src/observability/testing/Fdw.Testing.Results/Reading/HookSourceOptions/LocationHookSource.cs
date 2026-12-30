using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.HookSourceOptions;

/// <summary>A file, and its line when the reference gives one (<c>uri</c> and <c>location</c>): the form JavaScript and Ruby implementations write.</summary>
[TypeOption(typeof(HookSources), "Location")]
[ExcludeFromCodeCoverage]
public sealed class LocationHookSource : HookSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="LocationHookSource"/> class.</summary>
    public LocationHookSource()
        : base("Location")
    {
    }

    /// <inheritdoc />
    public override string? Source(JsonElement reference)
    {
        if (JsonText.Of(reference, "uri") is not { } uri)
        {
            return null;
        }

        return JsonText.Child(reference, "location", out var location) && location.TryGetProperty("line", out var line) && line.ValueKind == JsonValueKind.Number
            ? $"{uri}:{line.GetInt32().ToString(CultureInfo.InvariantCulture)}"
            : uri;
    }
}
