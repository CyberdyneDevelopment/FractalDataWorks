using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections;

namespace Fdw.Data.DataNodes.Tests.Steps;

/// <summary>What one same-named containers scenario holds: the containers it states, the foreign keys it adds and what the build answered.</summary>
internal sealed class SameNamedContainersState
{
    /// <summary>Gets the containers the scenario's tables state, by path and container name, each with its configuration.</summary>
    public Dictionary<(string Path, string Container), DataContainerConfiguration> Containers { get; } = [];

    /// <summary>Gets the order the table stated the paths in.</summary>
    public List<string> PathOrder { get; } = [];

    /// <summary>Gets or sets the built store, when the build was accepted.</summary>
    public IDataStore? Store { get; set; }

    /// <summary>Gets or sets what the build answered.</summary>
    public IGenericResult<IDataStore>? Answer { get; set; }
}
