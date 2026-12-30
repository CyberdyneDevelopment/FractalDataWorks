using System;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Where a load writes: a resolved container and the connection that serves it (FDW-1109).
/// </summary>
public sealed class LoadTarget
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LoadTarget"/> class.
    /// </summary>
    /// <param name="description">The data set or container this resolves, for messages.</param>
    /// <param name="container">The resolved container.</param>
    /// <param name="connectionId">The connection of the container's data store.</param>
    public LoadTarget(string description, IDataContainer container, Guid connectionId)
    {
        Description = description;
        Container = container;
        ConnectionId = connectionId;
    }

    /// <summary>Gets the data set or container this resolves, for messages.</summary>
    public string Description { get; }

    /// <summary>Gets the resolved container.</summary>
    public IDataContainer Container { get; }

    /// <summary>Gets the connection of the container's data store.</summary>
    public Guid ConnectionId { get; }

    /// <summary>Makes the same target at another path and/or file name (FDW-3193), through the one way a container is moved.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the load is, for the refusal message.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="pathPart">The path part to use in place of the declared one; none or blank keeps it.</param>
    /// <param name="namePart">The name part to use in place of the declared one; none or blank keeps it.</param>
    /// <returns>The moved target, or a failure when the container's path cannot be moved.</returns>
    [ReturnsResultCodes(20217)]
    public Result<LoadTarget> Readdressed<TOwner>(string owner, ILogger<TOwner> logger, string? pathPart, string? namePart)
        => ReaddressedContainer.TryMake(Container, pathPart, namePart) is { } moved
            ? Result<LoadTarget>.Succeeded(new LoadTarget(string.Concat(Description, " as ", moved.Name), moved, ConnectionId))
            : Failure.From(PipelineRunLog<TOwner>.LoadTargetUnusable(logger, owner, Description, "the path of its container cannot be moved to another place"));
}
