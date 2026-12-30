using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Results;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications;

/// <summary>
/// The notification channel a name stands for within one tenant: the tenant's own channel, or the one the platform shares when the tenant has none.
/// </summary>
/// <remarks>The send and the save use this one choice, so a rule or a level that was saved is sent through the channel its save found.</remarks>
public static class NotificationChannelChoice
{
    private const string PathName = "notify";
    private const string ContainerName = "Notification";
    private const string IdColumn = "Id";
    private const string TenantColumn = "TenantId";

    /// <summary>The channels of a name that belong to the tenant or that the platform shares.</summary>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The condition on the channel's row.</returns>
    public static IFilterNode Candidates(string name, Guid tenantId)
        => new FilterGroup
        {
            Operator = LogicalOperator.And,
            Nodes = [Equal("Name", name), MemberScope.OrPlatform(MemberScope.OfTenant(tenantId))],
        };

    /// <summary>Chooses among the candidate rows.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="rows">The rows <see cref="Candidates"/> selected.</param>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The channel's Id; <c>ChannelNotInTenant</c> when there is no row; <c>ConfigurationNameAmbiguous</c> when the platform shares more than one.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<Guid> Choose<TOwner>(IReadOnlyList<ConfigurationRow> rows, string name, Guid tenantId, ILogger<TOwner> logger)
    {
        var own = rows.Where(row => row.Identifier(TenantColumn) == tenantId).ToList();
        var candidates = own.Count > 0 ? own : rows;
        return candidates.Count switch
        {
            0 => NotInTenant<Guid, TOwner>(name, tenantId, logger),
            1 when candidates[0].Identifier(IdColumn) is { } id => Result<Guid>.Succeeded(id),
            _ => Failure.From(
                ServicesResultCodes.ByName("ConfigurationNameAmbiguous"),
                logger,
                ResultDetails.Create("type", nameof(INotificationImplementationConfiguration), "name", name, "count", candidates.Count)
                    .With("ids", string.Join(", ", candidates.Select(row => row.Identifier(IdColumn)?.ToString("D", CultureInfo.InvariantCulture))))),
        };
    }

    /// <summary>Checks, inside the unit of a write, that the tenant of the row that was written can use each channel it states.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="unit">The unit of work of the write.</param>
    /// <param name="holder">The container of the row that states the channels.</param>
    /// <param name="holderId">The row's durable Id.</param>
    /// <param name="channels">The names of the channels.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when each one is there; otherwise the refusal of <see cref="Choose"/>, or the failure of a read.</returns>
    /// <remarks>The tenant is read from the row, because the database sets it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Check<TOwner>(
        ConfigurationWriteScope unit,
        DataStoreTarget holder,
        Guid holderId,
        IReadOnlyCollection<string> channels,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        if (channels.Count == 0)
        {
            return Result.Succeeded();
        }

        var owner = await TenantOf(unit, holder, holderId, logger, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var tenant))
        {
            return owner.PassUp();
        }

        foreach (var channel in channels.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var rows = await Rows(unit, new DataStoreTarget(holder.DataStore, PathName, ContainerName), Candidates(channel, tenant), cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var found) || found is null)
            {
                return rows.PassUp();
            }

            var chosen = Choose(found, channel, tenant, logger);
            if (!chosen.IsSuccess)
            {
                return chosen.PassUp();
            }
        }

        return Result.Succeeded();
    }

    /// <summary>The refusal of a name that neither the tenant nor the platform has a channel of.</summary>
    /// <typeparam name="T">The value of the refused answer.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns><c>ChannelNotInTenant</c>.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result<T> NotInTenant<T, TOwner>(string name, Guid tenantId, ILogger<TOwner> logger)
        => Failure.From(
            NotificationResultCodes.ByName("ChannelNotInTenant"),
            logger,
            ResultDetails.Create("ChannelName", name, "TenantId", tenantId));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<Guid>> TenantOf<TOwner>(
        ConfigurationWriteScope unit, DataStoreTarget holder, Guid holderId, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var rows = await Rows(unit, holder, Equal(IdColumn, holderId), cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var found))
        {
            return rows.PassUp<Guid>();
        }

        if (found is not [var row, ..])
        {
            return NoTenant(ServicesResultCodes.ByName("CitedMemberTenantNotStated"), holder, holderId, "no current row has the id", logger);
        }

        return row.Identifier(TenantColumn) is { } tenant
            ? Result<Guid>.Succeeded(tenant)
            : NoTenant(ServicesResultCodes.ByName("CitedMemberTenantUnavailable"), holder, holderId, "the row states no tenant", logger);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result<Guid> NoTenant<TOwner>(IResultCode code, DataStoreTarget holder, Guid holderId, string reason, ILogger<TOwner> logger)
        => Failure.From(
            code,
            logger,
            ResultDetails.Create("id", holderId, "container", string.Concat(holder.Path, ".", holder.Container), "reason", reason));

    // The current rows a condition selects, read on the connection of the unit, which holds the locks of the write.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyList<ConfigurationRow>>> Rows(
        ConfigurationWriteScope unit, DataStoreTarget target, IFilterNode condition, CancellationToken cancellationToken)
    {
        var read = await unit.Read<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>
            {
                Filter = new FilterExpression
                {
                    Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("IsCurrent", true), Equal("IsDeleted", false), condition] },
                },
            },
            target,
            cancellationToken).ConfigureAwait(false);
        return read.HasSucceeded(out var rows) && rows is not null
            ? Result<IReadOnlyList<ConfigurationRow>>.Succeeded([.. rows.Select(row => new ConfigurationRow(row))])
            : read.PassUp<IReadOnlyList<ConfigurationRow>>();
    }

    private static FilterCondition Equal(string property, object value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value };
}
