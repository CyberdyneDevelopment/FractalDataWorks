using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings;

/// <summary>
/// The start check of what the inherited settings read (FDW-8233): <see cref="InheritedSettings"/> reads the server, tenant and organization settings
/// together, every domain row and every implementation row of the three, so a store that declares part of them fails every read at run time. A store
/// that declares any container of the tenant or organization settings declares all of them; a store that declares none reads no inherited settings and
/// is not checked, whatever it declares of the server settings, which the server setting provider reads alone.
/// </summary>
/// <remarks>
/// The names come from the registered providers (<see cref="SettingsLayer"/>), never from this class. Containers are matched by name within the store,
/// across its paths, as the descriptions check matches them (<c>IDescriptionQueries.DeclaredBeside</c>).
/// </remarks>
public static class InheritedSettingsContainers
{
    /// <summary>Checks each store the layers live in.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateways">Gives each store's declared tree.</param>
    /// <param name="layers">The server, tenant and organization settings, as their providers state them.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the refusal of the first store that declares part of what the inherited settings read; a failure to reach a store.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Check<TOwner>(IConfigurationGatewayProvider gateways, IReadOnlyList<SettingsLayer> layers, ILogger<TOwner> logger)
    {
        foreach (var inStore in layers.GroupBy(layer => layer.DataStore, StringComparer.Ordinal))
        {
            var checkedStore = CheckStore(gateways, inStore.Key, [.. inStore], logger);
            if (!checkedStore.IsSuccess)
                return checkedStore;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result CheckStore<TOwner>(IConfigurationGatewayProvider gateways, string dataStore, IReadOnlyList<SettingsLayer> layers, ILogger<TOwner> logger)
    {
        var gateway = gateways.Get(dataStore);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp();

        // A success that holds no gateway checks nothing, so it is a refusal, never a pass. The shipped provider never answers one; another
        // implementation of the interface may.
        if (gatewayValue is not { } tree)
            return Failure.From(SettingsLog<TOwner>.InheritedSettingsStoreUnanswered(logger, dataStore));

        var declared = new HashSet<string>(
            tree.DataStores
                .Where(store => string.Equals(store.Name, dataStore, StringComparison.Ordinal))
                .SelectMany(store => store.Paths)
                .SelectMany(path => path.Containers)
                .Select(container => container.Name),
            StringComparer.Ordinal);

        var bringing = layers.Where(layer => layer.Inherited).SelectMany(layer => layer.Containers).Where(declared.Contains).ToList();
        if (bringing.Count == 0)
            return Result.Succeeded();

        var missing = layers.SelectMany(layer => layer.Containers).Where(name => !declared.Contains(name)).ToList();
        return missing.Count == 0
            ? Result.Succeeded()
            : Failure.From(SettingsLog<TOwner>.InheritedSettingsIncomplete(logger, dataStore, string.Join(", ", bringing), string.Join(", ", missing)));
    }
}
