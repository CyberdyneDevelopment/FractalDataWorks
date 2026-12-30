using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Tests.Shared;

/// <summary>The rows a save of a notification rule or an Alert policy reads in its unit, held in memory: the row that was written, and the notification channels of every tenant.</summary>
internal sealed class NotificationChannelRows
{
    private readonly List<Dictionary<string, object?>> _channels = [];
    private readonly List<Dictionary<string, object?>> _holders = [];

    /// <summary>Stores a channel.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="tenantId">Its tenant.</param>
    /// <returns>Its Id.</returns>
    internal Guid Channel(string name, Guid tenantId)
    {
        var id = Guid.NewGuid();
        _channels.Add(Row(id, name, tenantId));
        return id;
    }

    /// <summary>Stores the row of a rule or a policy.</summary>
    /// <param name="id">Its Id.</param>
    /// <param name="tenantId">Its tenant.</param>
    internal void Holder(Guid id, Guid tenantId) => _holders.Add(Row(id, "holder", tenantId));

    /// <summary>The channels a condition selects.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>The rows.</returns>
    internal IReadOnlyList<ConfigurationRow> Channels(IFilterNode condition) => [.. _channels.Where(row => Selects(condition, row)).Select(row => new ConfigurationRow(row))];

    /// <summary>Opens a unit that reads these rows.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The unit.</returns>
    internal async Task<ConfigurationWriteScope> Unit(CancellationToken cancellationToken)
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        transaction
            .Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget target, CancellationToken _) =>
            {
                var condition = ((QueryCommand<Dictionary<string, object?>>)command).Filter!.Root!;
                var rows = string.Equals(target.Container, "Notification", StringComparison.Ordinal) ? _channels : _holders;
                return Result<IEnumerable<Dictionary<string, object?>>>.Succeeded([.. rows.Where(row => Selects(condition, row))]);
            });
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(transaction.Object));
        return (await ConfigurationWriteScope.Begin(gateway.Object, "PlatformConfiguration", NullLogger<NotificationChannelRows>.Instance, cancellationToken)).ShouldHaveSucceeded();
    }

    private static Dictionary<string, object?> Row(Guid id, string name, Guid tenantId)
        => new(StringComparer.Ordinal) { ["Id"] = id, ["Name"] = name, ["TenantId"] = tenantId, ["IsCurrent"] = true, ["IsDeleted"] = false };

    private static bool Selects(IFilterNode condition, Dictionary<string, object?> row)
        => FilterNodeKinds.Matches(condition, one => ((FilterOperatorBase)one.Operator).Matches(row[one.PropertyName], one.Value));
}
