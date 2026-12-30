using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Builds the <see cref="DataStoreDiscoveryOptions"/> of a discovery from the choices its request states (FDW-3823).
/// </summary>
/// <remarks>
/// A selection the caller makes has no default. Which schemas are left out and whether views,
/// indexes, foreign keys and descriptions are read are the caller's choices, so each is required on the request and a request that
/// leaves one out is refused, naming it. An empty excluded list is a stated choice (exclude none); only a missing one is refused.
/// </remarks>
public static class DataStoreDiscoveryChoices
{
    /// <summary>Builds the options, or the failure naming every choice the request leaves out.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="excludedSchemas">The schemas to leave out.</param>
    /// <param name="includeOnlySchemas">The only schemas to read; null reads every schema not excluded.</param>
    /// <param name="discoverViews">Whether views are read.</param>
    /// <param name="discoverIndexes">Whether indexes are read.</param>
    /// <param name="discoverForeignKeys">Whether foreign keys are read.</param>
    /// <param name="discoverDescriptions">Whether descriptions are read.</param>
    /// <param name="owner">What is discovered, named in a failure.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The options, or the refusal.</returns>
    [ReturnsResultCodes(21102)]
    public static Result<DataStoreDiscoveryOptions> FromRequest<TOwner>(
        IEnumerable<string>? excludedSchemas,
        IEnumerable<string>? includeOnlySchemas,
        bool? discoverViews,
        bool? discoverIndexes,
        bool? discoverForeignKeys,
        bool? discoverDescriptions,
        string owner,
        ILogger<TOwner> logger)
    {
        var missing = new List<string>();
        if (excludedSchemas is null)
            missing.Add("ExcludedSchemas");
        if (discoverViews is null)
            missing.Add("DiscoverViews");
        if (discoverIndexes is null)
            missing.Add("DiscoverIndexes");
        if (discoverForeignKeys is null)
            missing.Add("DiscoverForeignKeys");
        if (discoverDescriptions is null)
            missing.Add("DiscoverDescriptions");
        if (missing.Count > 0)
            return Failure.From(SchemaDiscoveryLog<TOwner>.DiscoveryChoiceNotStated(logger, owner, string.Join(", ", missing)));

        return Result<DataStoreDiscoveryOptions>.Succeeded(new DataStoreDiscoveryOptions
        {
            ExcludedSchemas = [.. excludedSchemas!],
            IncludeOnlySchemas = includeOnlySchemas?.ToList(),
            DiscoverViews = discoverViews!.Value,
            DiscoverIndexes = discoverIndexes!.Value,
            DiscoverForeignKeys = discoverForeignKeys!.Value,
            DiscoverDescriptions = discoverDescriptions!.Value,
        });
    }
}
