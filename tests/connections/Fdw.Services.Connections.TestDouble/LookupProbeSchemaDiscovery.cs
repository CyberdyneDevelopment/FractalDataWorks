using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.TestDouble;

/// <summary>A discovery option that discovers, for <see cref="LookupProbeConnectionType"/> (FDW-7988): the framework itself declares none.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(SchemaDiscoveryTypes), OptionName)]
public sealed class LookupProbeSchemaDiscovery() : SchemaDiscoveryTypeBase(
    name: OptionName,
    displayName: "Lookup probe",
    description: "Reads one table through the lookup probe connection kind of the tests.",
    discoversSchema: true)
{
    /// <summary>The option's name.</summary>
    public const string OptionName = "LookupProbe";
}
