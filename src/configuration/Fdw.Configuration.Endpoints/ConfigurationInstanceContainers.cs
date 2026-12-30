using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Configuration.Endpoints.Logging;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Configuration.Endpoints;

/// <summary>The containers the configuration instance routes read.</summary>
/// <remarks>
/// They are the containers of the platform store that are marked in the host's <c>configurationSchema.json</c> (<see cref="ConfigurationInstanceMark"/>).
/// No container is picked or left out by its name.
/// </remarks>
internal static class ConfigurationInstanceContainers
{
    /// <summary>The marked containers of the platform store.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="containers">The containers to pick from.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The marked containers in the order given, or a failure when a marked one cannot hold configuration instances.</returns>
    [ReturnsResultCodes(61001)]
    internal static Result<List<IDataContainer>> Of<TOwner>(IReadOnlyList<IDataContainer> containers, ILogger<TOwner> logger)
    {
        var marked = new List<IDataContainer>();
        foreach (var container in containers)
        {
            if (!container.HoldsConfigurationInstances()
                || !string.Equals(container.Parent.Store.Name, PlatformConnection.Name, StringComparison.Ordinal))
            {
                continue;
            }

            if (WrongDeclaration(container) is { } reason)
                return Failure.From(ConfigurationEndpointLog<TOwner>.InstanceContainerMisdeclared(logger, container.Parent.Name, container.Name, reason));

            marked.Add(container);
        }

        return Result<List<IDataContainer>>.Succeeded(marked);
    }

    /// <summary>Reads the container's current rows. The retired versions and the deleted rows of a container that keeps them are not read.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateway">The gateway of the platform store.</param>
    /// <param name="container">A marked container.</param>
    /// <param name="name">The name of the rows to read, or null to read every row.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows, keyed by column.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IEnumerable<Dictionary<string, object?>>>> CurrentRows<TOwner>(
        IDataGateway gateway, IDataContainer container, string? name, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var query = DataQuery.From<Dictionary<string, object?>>(PlatformConnection.Name, container.Parent.Name, container.Name);
        if (Field(container, "IsCurrent") is not null)
            query.Where("IsCurrent", true);

        if (Field(container, "IsDeleted") is not null)
            query.Where("IsDeleted", false);

        if (name is not null)
            query.Where("Name", name);

        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(query.Build(), cancellationToken).ConfigureAwait(false);
        if (read.HasSucceeded(out _) || read.IsCancelled)
            return read;

        return read.Caused(ConfigurationEndpointLog<TOwner>.ContainerNotRead(logger, container.Parent.Name, container.Name, read.CurrentMessage ?? string.Empty));
    }

    // A container whose rows hang from another container's rows holds part of a configuration, and its values can be secrets (FDW-4644).
    private static string? WrongDeclaration(IDataContainer container)
    {
        if (container.IsOwnedByAnotherContainer())
            return "its keys hold its rows under the rows of another container";

        if (Field(container, "Id")?.ExplicitType?.ClrType != typeof(Guid))
            return "it has no field 'Id' that holds a Guid";

        return Field(container, "Name") is null ? "it has no field 'Name'" : null;
    }

    private static IField? Field(IDataContainer container, string name)
        => container.Schema.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.Ordinal));
}
