using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

/// <summary>One name, one current row among the tenants whose rows every tenant reads (<see cref="PlatformTenants.Shared"/>, FDW-10905).</summary>
/// <remarks>A tenant without a row of its own reads the shared rows by name, and two of one name are refused as ambiguous.</remarks>
public static class SharedConfigurationName
{
    /// <summary>Refuses a name for a shared row when another shared row has it.</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="unit">The unit of work of the write.</param>
    /// <param name="table">The domain table.</param>
    /// <param name="id">The Id of the member that is written.</param>
    /// <param name="name">The name the write gives it.</param>
    /// <param name="tenantId">The tenant the write gives it. A tenant-owned record without one is refused before its name is asked about.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the tenant is not a shared one or no other shared row has the name; otherwise the refusal, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Admits<TDomain, TOwner>(
        ConfigurationWriteScope unit, DataStoreTarget table, Guid id, string name, Guid? tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
        where TDomain : DomainConfiguration, ITenantOwnedDomainConfiguration
    {
        if (tenantId is not { } tenant || !PlatformTenants.Shared.Contains(tenant))
            return Result.Succeeded();

        var read = await unit.Read<IEnumerable<TDomain>>(SharedRows<TDomain>(name), table, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var rows) || rows is null)
            return read.PassUp();

        return rows.FirstOrDefault(row => row.Id != id) is { } other
            ? Failure.From(DefaultConfigurationProviderLog<TOwner>.NameHeldBySharedRow(logger, table.Container, name, other.Id, other.TenantId))
            : Result.Succeeded();
    }

    private static QueryCommand<TDomain> SharedRows<TDomain>(string name)
        => new()
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        Condition("Equal", "IsCurrent", true),
                        Condition("Equal", "IsDeleted", false),
                        Condition("Equal", nameof(DomainConfiguration.Name), name),
                        Condition("In", nameof(ITenantOwnedDomainConfiguration.TenantId), PlatformTenants.Shared.Cast<object?>().ToList()),
                    ],
                },
            },
        };

    private static FilterCondition Condition(string comparison, string property, object value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName(comparison), Value = value };
}
