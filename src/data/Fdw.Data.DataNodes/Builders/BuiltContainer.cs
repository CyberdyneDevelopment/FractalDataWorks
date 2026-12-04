using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;

namespace Fdw.Services.Data.Builders;

/// <summary>One container of the store being built: its configuration, its path's configuration and the field nodes built for it (pass 1 of the store build).</summary>
/// <param name="config">The container's configuration row.</param>
/// <param name="path">The configuration of the path that holds it.</param>
/// <param name="fields">The field nodes built for it, in ordinal order.</param>
internal sealed class BuiltContainer(
    DataContainerConfiguration config,
    DataPathConfiguration path,
    IReadOnlyList<IDataField> fields)
{
    /// <summary>Gets the container's configuration row.</summary>
    public DataContainerConfiguration Config { get; } = config;

    /// <summary>Gets the configuration of the path that holds the container.</summary>
    public DataPathConfiguration Path { get; } = path;

    /// <summary>Gets the field nodes built for the container, in ordinal order.</summary>
    public IReadOnlyList<IDataField> Fields { get; } = fields;
}
