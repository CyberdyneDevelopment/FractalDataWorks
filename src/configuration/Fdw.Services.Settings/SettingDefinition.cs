using System.Collections.Generic;

namespace Fdw.Services.Settings;

/// <summary>Metadata describing a well-known server setting.</summary>
/// <param name="DataType">The value's data type (e.g. "String", "Int32", "Boolean").</param>
/// <param name="Description">A human-readable description of the setting.</param>
public readonly record struct SettingDefinition(string DataType, string Description)
{
    /// <summary>
    /// Gets a value indicating whether only a platform administrator writes the setting (FDW-8429): the host's administrator role held while
    /// acting in the global tenant, or the system context working for no tenant. Another global tenant caller with the right to write server
    /// settings is refused.
    /// </summary>
    public bool PlatformAdministratorOnly { get; init; }

    /// <summary>
    /// Gets the values the setting may state, when it is held to a set of choices (FDW-8428): a write of any other value is refused, and the refusal lists these.
    /// Null for a setting that takes any value its data type allows. The list is read from the collection that owns the choices, never written out again here.
    /// </summary>
    public IReadOnlyList<string>? AllowedValues { get; init; }

    /// <summary>
    /// Gets a value indicating whether the platform refuses to work without the setting (FDW-10803): a host does not start, or its calls are refused, while the
    /// setting is off. A write that leaves it inactive or blank is refused. False for a setting whose remarks describe a state a host may be left in.
    /// </summary>
    public bool Required { get; init; }
}
