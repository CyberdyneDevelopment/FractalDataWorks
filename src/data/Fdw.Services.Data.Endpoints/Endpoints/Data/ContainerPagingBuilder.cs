using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;
using Fdw.Services.Data.DataStores;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Reads, checks, stores and reports the paging a container states for itself (FDW-5562), for every endpoint that carries it. The one place the request's
/// members become the container's, so add, create and set cannot disagree.
/// </summary>
/// <remarks>
/// What a style reads, and what it needs, is the store type's to say (<see cref="IDataStoreType.ContainerPaging"/>), so nothing here names a connection type.
/// </remarks>
internal static class ContainerPagingBuilder
{
    /// <summary>Finds a container of a data store by its durable id, with the store it is in.</summary>
    /// <param name="stores">The data store provider.</param>
    /// <param name="dataStoreName">The data store's name.</param>
    /// <param name="containerId">The container's durable id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The container and its store; success with none when the store has no such container; or a structured failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<ContainerLocation?>> Locate(
        IDataStoreConfigurationProvider stores, string dataStoreName, Guid containerId, CancellationToken ct)
    {
        var store = await PermittedDataStore.Find(stores, dataStoreName, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue))
            return store.PassUp<ContainerLocation?>();

        var container = storeValue?.Paths.SelectMany(path => path.Containers).FirstOrDefault(candidate => candidate.Id == containerId);
        return storeValue is null || container is null ? Result<ContainerLocation?>.NoValue() : Result<ContainerLocation?>.Succeeded(new ContainerLocation(storeValue, container));
    }

    /// <summary>Reports what a container states for its own paging and the paging it reads with.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stores">The data store provider.</param>
    /// <param name="connections">The connection provider.</param>
    /// <param name="found">The container and its store.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The report, or a structured failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<DataStoreContainerPagingDto>> Report<TOwner>(
        IDataStoreConfigurationProvider stores, IConnectionConfigurationProvider connections, ContainerLocation found, ILogger<TOwner> logger, CancellationToken ct)
    {
        var paging = await Detail(stores, connections, found.Store, found.Container, logger, ct).ConfigureAwait(false);
        if (!paging.HasSucceeded(out var pagingValue))
            return paging.PassUp<DataStoreContainerPagingDto>();

        return Result<DataStoreContainerPagingDto>.Succeeded(new DataStoreContainerPagingDto
        {
            ContainerId = found.Container.Id,
            ContainerName = found.Container.Name,
            HasPagingOverride = !string.IsNullOrWhiteSpace(found.Container.PagingStyle),
            PagingStyle = found.Container.PagingStyle,
            PagingSettings = Own(found.Container),
            Paging = pagingValue,
        });
    }

    /// <summary>Gets the style a request names: trimmed, or null when it names none.</summary>
    /// <param name="style">The style the request names.</param>
    /// <returns>The style, or null.</returns>
    internal static string? StyleOf(string? style) => string.IsNullOrWhiteSpace(style) ? null : style.Trim();

    /// <summary>Gets the settings a request states: only those with a value, by name, trimmed. A blank value states nothing.</summary>
    /// <param name="settings">The settings the request sends, or null for none.</param>
    /// <returns>The settings stated.</returns>
    internal static Dictionary<string, string?> Stated(IDictionary<string, string?>? settings)
    {
        var stated = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (settings is null)
            return stated;

        foreach (var entry in settings)
        {
            if (!string.IsNullOrWhiteSpace(entry.Value))
                stated[entry.Key.Trim()] = entry.Value.Trim();
        }

        return stated;
    }

    /// <summary>Gets the settings a container states, by name.</summary>
    /// <param name="container">The container, with its paging settings read.</param>
    /// <returns>The settings it states.</returns>
    internal static Dictionary<string, string?> Own(DataContainerConfiguration container)
    {
        var own = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in container.PagingSettings.Where(row => row.IsCurrent && !row.IsDeleted))
            own[setting.Name] = setting.Value;

        return own;
    }

    /// <summary>Refuses paging a container states that its store type or its connection cannot take, or that its style does not read.</summary>
    /// <param name="storeType">The type of the container's data store.</param>
    /// <param name="connection">The connection of the container's data store.</param>
    /// <param name="containerName">The container, for the refusal.</param>
    /// <param name="style">The style the container names, or null.</param>
    /// <param name="settings">The settings the container states.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The refusal; a success when the container states no paging, or states paging that is valid.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result Refusal(
        IDataStoreType storeType,
        IConnectionImplementationConfiguration? connection,
        string containerName,
        string? style,
        IReadOnlyDictionary<string, string?> settings,
        ILogger logger)
    {
        if (style is null && settings.Count == 0)
            return Result.Succeeded();

        // A store with no connection (an abstract one, FDW-8723) pages nothing: its type declares no paging, and paging is judged against a connection.
        if (storeType.ContainerPaging is not { } rules || connection is null)
        {
            return Failure.From(DataServiceResultCodes.ByName("ContainerPagingNotForStore"), logger, ResultDetails.Create("container", containerName, "storeType", storeType.Name));
        }

        return rules.Check(connection, containerName, style, settings, logger);
    }

    /// <summary>Gives a container the paging a request states, replacing what it stated before and keeping the identity of a setting it states again.</summary>
    /// <param name="container">The container, with its paging settings read.</param>
    /// <param name="style">The style it now names, or null for its connection's.</param>
    /// <param name="settings">The settings it now states.</param>
    internal static void Apply(DataContainerConfiguration container, string? style, IReadOnlyDictionary<string, string?> settings)
    {
        var kept = container.PagingSettings.Where(row => row.IsCurrent && !row.IsDeleted).ToList();
        container.PagingStyle = style;
        container.PagingSettings = [.. settings.Select(entry => new DataContainerPagingSettingConfiguration
        {
            Id = IdOf(kept, entry.Key),
            Name = entry.Key,
            Value = entry.Value ?? string.Empty,
        })];
    }

    // The identity a setting the container already states keeps across saves; a setting it did not state before is a new row.
    private static Guid IdOf(List<DataContainerPagingSettingConfiguration> kept, string name)
    {
        var existing = kept.FirstOrDefault(row => string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase));
        return existing is null ? Guid.CreateVersion7() : existing.Id;
    }

    /// <summary>Reads a container's paging settings without reading the rest of its data store.</summary>
    /// <param name="provider">The data store provider.</param>
    /// <param name="dataStoreName">The data store the container is in.</param>
    /// <param name="containerId">The container's durable id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The settings, or a structured failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<List<DataContainerPagingSettingConfiguration>>> Read(
        IDataStoreConfigurationProvider provider, string dataStoreName, Guid containerId, CancellationToken ct)
    {
        var settings = await provider.Get<DataContainerConfiguration, DataContainerPagingSettingConfiguration>(
            dataStoreName, containerId, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        return !settings.HasSucceeded(out var settingsValue)
            ? settings.PassUp<List<DataContainerPagingSettingConfiguration>>()
            : Result<List<DataContainerPagingSettingConfiguration>>.Succeeded([.. settingsValue!]);
    }

    /// <summary>Works out the paging a container of a data store reads with, for the container's detail: reads the container's settings and its store's connection.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stores">The data store provider.</param>
    /// <param name="connections">The connection provider.</param>
    /// <param name="store">The container's data store, read as a record.</param>
    /// <param name="container">The container, read as a record; its paging settings are read into it.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The paging with where each value came from; success with none when the store's containers do not page or no style is stated at either level; or a structured failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<ContainerPagingDto?>> Detail<TOwner>(
        IDataStoreConfigurationProvider stores,
        IConnectionConfigurationProvider connections,
        IDataStoreImplementationConfiguration store,
        DataContainerConfiguration container,
        ILogger<TOwner> logger,
        CancellationToken ct)
    {
        var storeType = DataStoreTypes.ByName(store.Implementation);
        if (storeType.ContainerPaging is null)
            return Result<ContainerPagingDto?>.NoValue();

        var connectionId = DataStoreConnection.Of(store.Name, store.ConnectionId, store.Implementation, logger);
        if (!connectionId.HasSucceeded(out var connectionIdValue))
            return connectionId.PassUp<ContainerPagingDto?>();

        var connection = await connections.Get(connectionIdValue, ct).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var connectionValue))
            return connection.Caused(DataStoreEndpointLog<TOwner>.ConnectionNameUnresolved(logger, store.ConnectionId, store.Name)).WithoutValue().PassUp<ContainerPagingDto?>();

        if (connectionValue is null)
            return Failure.From(DataStoreEndpointLog<TOwner>.ConnectionNameUnresolved(logger, connectionIdValue, store.Name));

        var settings = await Read(stores, store.Name, container.Id, ct).ConfigureAwait(false);
        if (!settings.HasSucceeded(out var settingsValue))
            return settings.PassUp<ContainerPagingDto?>();

        container.PagingSettings = settingsValue!;
        return View(storeType, connectionValue, container, logger);
    }

    /// <summary>Works out the paging a container reads with, for the container's detail.</summary>
    /// <param name="storeType">The type of the container's data store.</param>
    /// <param name="connection">The connection of the container's data store.</param>
    /// <param name="container">The container, with its paging settings read.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The paging with where each value came from; success with none when the store does not page its containers or no style is stated at either level.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result<ContainerPagingDto?> View(
        IDataStoreType storeType, IConnectionImplementationConfiguration connection, DataContainerConfiguration container, ILogger logger)
    {
        if (storeType.ContainerPaging is not { } rules)
            return Result<ContainerPagingDto?>.NoValue();

        var resolved = rules.Resolve(connection, container.Name, container.PagingStyle, Own(container), logger);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<ContainerPagingDto?>();

        if (resolvedValue is not { } view)
            return Result<ContainerPagingDto?>.NoValue();

        return Result<ContainerPagingDto?>.Succeeded(new ContainerPagingDto
        {
            Style = view.Style,
            StyleSource = view.StyleSource,
            Settings = [.. view.Settings.Select(value => new ContainerPagingValueDto { Name = value.Name, Value = value.Value, Source = value.Source })],
        });
    }
}
