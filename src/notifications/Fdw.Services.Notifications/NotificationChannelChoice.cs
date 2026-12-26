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
    /// <param name="rows">The rows <see cref="Candidates"/> selected.</param>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The channel's Id; <c>ChannelNotInTenant</c> when there is no row; <c>ConfigurationNameAmbiguous</c> when the platform shares more than one.</returns>
    public static IGenericResult<Guid> Choose(IReadOnlyList<ConfigurationRow> rows, string name, Guid tenantId, ILogger logger)
    {
        var own = rows.Where(row => row.Identifier(TenantColumn) == tenantId).ToList();
        var candidates = own.Count > 0 ? own : rows;
        return candidates.Count switch
        {
            0 => NotInTenant<Guid>(name, tenantId, logger),
            1 when candidates[0].Identifier(IdColumn) is { } id => GenericResult<Guid>.Success(id),
            _ => GenericResult<Guid>.Failure(
                ServicesResultCodes.ByName("ConfigurationNameAmbiguous"),
                logger,
                ResultDetails.Create("type", nameof(INotificationImplementationConfiguration), "name", name, "count", candidates.Count)
                    .With("ids", string.Join(", ", candidates.Select(row => row.Identifier(IdColumn)?.ToString("D", CultureInfo.InvariantCulture))))),
        };
    }

    /// <summary>Checks, inside the unit of a write, that the tenant of the row that was written can use each channel it states.</summary>
    /// <param name="unit">The unit of work of the write.</param>
    /// <param name="holder">The container of the row that states the channels.</param>
    /// <param name="holderId">The row's durable Id.</param>
    /// <param name="channels">The names of the channels.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when each one is there; otherwise the refusal of <see cref="Choose"/>, or the failure of a read.</returns>
    /// <remarks>The tenant is read from the row, because the database sets it.</remarks>
    public static async Task<IGenericResult> Check(
        ConfigurationWriteScope unit,
        DataStoreTarget holder,
        Guid holderId,
        IReadOnlyCollection<string> channels,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (channels.Count == 0)
        {
            return GenericResult.Success();
        }

        var owner = await TenantOf(unit, holder, holderId, logger, cancellationToken).ConfigureAwait(false);
        if (owner.IsFailure)
        {
            return owner;
        }

        foreach (var channel in channels.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var rows = await Rows(unit, new DataStoreTarget(holder.DataStore, PathName, ContainerName), Candidates(channel, owner.Value), cancellationToken).ConfigureAwait(false);
            if (rows.IsFailure)
            {
                return rows;
            }

            var chosen = Choose(rows.Value!, channel, owner.Value, logger);
            if (chosen.IsFailure)
            {
                return chosen;
            }
        }

        return GenericResult.Success();
    }

    /// <summary>The refusal of a name that neither the tenant nor the platform has a channel of.</summary>
    /// <typeparam name="T">The value of the refused answer.</typeparam>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns><c>ChannelNotInTenant</c>.</returns>
    internal static IGenericResult<T> NotInTenant<T>(string name, Guid tenantId, ILogger logger)
        => GenericResult<T>.Failure(
            NotificationResultCodes.ByName("ChannelNotInTenant"),
            logger,
            ResultDetails.Create("ChannelName", name, "TenantId", tenantId));

    private static async Task<IGenericResult<Guid>> TenantOf(
        ConfigurationWriteScope unit, DataStoreTarget holder, Guid holderId, ILogger logger, CancellationToken cancellationToken)
    {
        var rows = await Rows(unit, holder, Equal(IdColumn, holderId), cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure)
        {
            return rows.ToNewResult<Guid>();
        }

        if (rows.Value is not [var row, ..])
        {
            return NoTenant(ServicesResultCodes.ByName("CitedMemberTenantNotStated"), holder, holderId, "no current row has the id", logger);
        }

        return row.Identifier(TenantColumn) is { } tenant
            ? GenericResult<Guid>.Success(tenant)
            : NoTenant(ServicesResultCodes.ByName("CitedMemberTenantUnavailable"), holder, holderId, "the row states no tenant", logger);
    }

    private static IGenericResult<Guid> NoTenant(IResultCode code, DataStoreTarget holder, Guid holderId, string reason, ILogger logger)
        => GenericResult<Guid>.Failure(
            code,
            logger,
            ResultDetails.Create("id", holderId, "container", string.Concat(holder.Path, ".", holder.Container), "reason", reason));

    // The current rows a condition selects, read on the connection of the unit, which holds the locks of the write.
    private static async Task<IGenericResult<IReadOnlyList<ConfigurationRow>>> Rows(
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
        return read.IsSuccess && read.Value is { } rows
            ? GenericResult<IReadOnlyList<ConfigurationRow>>.Success([.. rows.Select(row => new ConfigurationRow(row))])
            : read.ToNewResult<IReadOnlyList<ConfigurationRow>>();
    }

    private static FilterCondition Equal(string property, object value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value };
}
