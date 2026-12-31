using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Reads the setting <c>WorkspaceItemTypeLimit</c> as it stands for a tenant, and refuses an item type outside it.</summary>
/// <remarks>A read that fails is a failure and never no limit.</remarks>
internal sealed class WorkspaceItemTypeLimit(IInheritedSettings settings, ILogger logger)
{
    /// <summary>Checks the item types a workspace of a tenant is to hold.</summary>
    /// <param name="owner">The workspace's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="itemTypes">The item types' names.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success, or <c>WorkspaceItemTypeOutsideTenantLimit</c> for the first one the tenant does not allow.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(string owner, Guid tenantId, IReadOnlyCollection<string> itemTypes, CancellationToken cancellationToken = default)
    {
        const string name = SettingDefinitions.WorkspaceItemTypeLimit;
        var read = await settings.InForce(SettingScope.ForTenant(tenantId), [name], cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } inForce) return read.PassUp();
        if (inForce.Count == 0 || string.IsNullOrWhiteSpace(inForce[0].Value)) return Result.Succeeded();

        var allowed = inForce[0].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var outside = itemTypes.FirstOrDefault(itemType => !allowed.Contains(itemType, StringComparer.Ordinal));
        return outside is null
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeOutsideTenantLimit"), logger,
                ResultDetails.Create("name", owner, "itemType", outside, "allowed", string.Join(", ", allowed)));
    }
}
