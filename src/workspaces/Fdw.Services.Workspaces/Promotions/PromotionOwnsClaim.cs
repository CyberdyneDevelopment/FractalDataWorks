using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>
/// Takes an item's <c>Owns</c> row away from the source inside the unit that writes the move, and checks that exactly one row was retired (FDW-8982).
/// </summary>
/// <remarks>
/// The refusals were judged before the unit opened, so between that judgement and this write a second promotion of the same item, or an archive of the source,
/// may have moved or released it. The row is read again in the unit and must be the one row of the source; the retire is read for the rows it retired and
/// must have retired one. Anything else is <c>PromotionItemChanged</c>, and the unit rolls back, so an item is never moved twice and never moved from a
/// workspace that no longer owns it. Rows affected are read, not assumed.
/// </remarks>
internal sealed class PromotionOwnsClaim
{
    private const string ResourceContainer = "WorkspaceResource";

    private readonly string _dataStoreName;
    private readonly string _pathName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PromotionOwnsClaim"/> class.</summary>
    /// <param name="dataStoreName">The configuration connection the workspace rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="logger">The logger.</param>
    public PromotionOwnsClaim(string dataStoreName, string pathName, ILogger logger)
    {
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _logger = logger;
    }

    /// <summary>Retires the source's <c>Owns</c> row of an item in the unit.</summary>
    /// <param name="unit">The unit of work that writes the move.</param>
    /// <param name="source">The workspace the item leaves.</param>
    /// <param name="item">The item.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when exactly one row was held and retired; <c>PromotionItemChanged</c> otherwise; a failure of the read or the write, passed up as it is.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Retire(
        ConfigurationWriteScope unit, IWorkspaceImplementationConfiguration source, PreparedPromotionItem item, CancellationToken cancellationToken)
    {
        var target = new DataStoreTarget(_dataStoreName, _pathName, ResourceContainer);
        var query = new QueryCommandBuilder<Dictionary<string, object?>>(_dataStoreName, _pathName, ResourceContainer)
            .Where("ResourceType", item.Item.Kind.Name)
            .Where("ResourceId", item.Item.Id)
            .Where("Relationship", WorkspaceResourceRelationships.Owns.Name)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(query, target, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.PassUp();

        List<Dictionary<string, object?>> held = [.. readValue];
        if (held.Count != 1 || !HeldUnder(held[0], source.Id, out var linkId))
            return Changed(source, item, held.Count);

        var retired = await unit.Write(
            new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [linkId], markDeleted: true), target, cancellationToken).ConfigureAwait(false);
        if (!retired.HasSucceeded(out var retiredValue) || retiredValue is not { } written)
            return retired.PassUp();


        return written.Retired.Count == 1 ? Result.Succeeded() : Changed(source, item, written.Retired.Count);
    }

    // The one row is the source's: it hangs from the source's Id, and states its own Id.
    private static bool HeldUnder(Dictionary<string, object?> row, Guid sourceId, out Guid linkId)
    {
        linkId = Guid.Empty;
        if (!row.TryGetValue("WorkspaceConfigurationId", out var under) || under is not Guid underId || underId != sourceId)
            return false;

        if (!row.TryGetValue("Id", out var id) || id is not Guid rowId)
            return false;

        linkId = rowId;
        return true;
    }

    [ReturnsResultCodes(41004)]
    private Result Changed(IWorkspaceImplementationConfiguration source, PreparedPromotionItem item, int rows) =>
        Failure.From(
            WorkspacesResultCodes.ByName("PromotionItemChanged"), _logger,
            ResultDetails.Create("name", source.Name, "kind", item.Item.Kind.Name, "label", item.Move.Label)
                .With("rows", rows.ToString(CultureInfo.InvariantCulture)));
}
