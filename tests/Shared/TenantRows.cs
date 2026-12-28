using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Moq;

namespace Fdw.Tests.Shared;

/// <summary>A domain table whose rows each belong to a tenant. A command finds the rows its filter selects, of every tenant.</summary>
/// <typeparam name="TDomain">The domain's record.</typeparam>
internal sealed class TenantRows<TDomain>
    where TDomain : DomainConfiguration
{
    internal const string Store = "PlatformConfiguration";
    internal const string Schema = "domain";

    private readonly (TDomain Row, Guid Tenant)[] _rows;

    private TenantRows(Guid? systemTenant, Guid? activeTenant, string table, (TDomain Row, Guid Tenant)[] rows)
    {
        _rows = rows;

        var transaction = new Mock<IDataGatewayTransaction>();
        transaction.Setup(t => t.Execute<IEnumerable<TDomain>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Found(command));
        transaction.Setup(t => t.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                    Selected(command).Select(held => new Dictionary<string, object?>(Keys(held.Row.Id), StringComparer.Ordinal) { ["TenantId"] = held.Tenant }).ToList()));
        transaction.Setup(t => t.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => GenericResult<ConfigurationWriteResult>.Success(Written(command)));
        transaction.Setup(t => t.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        transaction.Setup(t => t.Rollback(It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([DataStore(table)]);
        gateway.SetupGet(g => g.SystemContextTenant).Returns(systemTenant);
        gateway.SetupGet(g => g.ActiveTenant).Returns(activeTenant);
        gateway.Setup(g => g.BeginTransaction(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataGatewayTransaction>.Success(transaction.Object));
        gateway.Setup(g => g.Execute<IEnumerable<TDomain>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Found(command));

        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(g => g.KeyChunkSize).Returns(1000);
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));
        Gateways = gateways.Object;
    }

    /// <summary>Gets the gateways onto the table.</summary>
    internal IConfigurationGatewayProvider Gateways { get; }

    /// <summary>Gets the rows that were added.</summary>
    internal List<TDomain> Added { get; } = [];

    /// <summary>Gets the ids of the rows that were closed.</summary>
    internal List<object?> Closed { get; } = [];

    /// <summary>Reaches the table under a system context of a tenant.</summary>
    internal static TenantRows<TDomain> UnderASystemContextOf(Guid tenant, string table, params (TDomain Row, Guid Tenant)[] rows) => new(tenant, tenant, table, rows);

    /// <summary>Reaches the table as a person who acts in a tenant, or under a context without a tenant.</summary>
    internal static TenantRows<TDomain> ActingIn(Guid? tenant, string table, params (TDomain Row, Guid Tenant)[] rows) => new(null, tenant, table, rows);

    private static Dictionary<string, object?> Keys(Guid id) => new(StringComparer.Ordinal) { ["RowId"] = id };

    private static IDataStore DataStore(string table)
    {
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container(table)).Returns(GenericResult<IDataContainer>.Success(Mock.Of<IDataContainer>()));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Store);
        store.Setup(s => s.Path(Schema)).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        return store.Object;
    }

    private IGenericResult<IEnumerable<TDomain>> Found(IDataCommand command)
        => GenericResult<IEnumerable<TDomain>>.Success(Selected(command).Select(held => held.Row).ToList());

    private List<(TDomain Row, Guid Tenant)> Selected(IDataCommand command)
        => _rows.Where(held => command is not IQueryCommand { Filter.Root: { } root } || Meets(root, held.Row, held.Tenant)).ToList();

    private ConfigurationWriteResult Written(IDataCommand command)
    {
        if (command is IConfigurationRetireCommand retire)
        {
            Closed.AddRange(retire.KeyValues);
            return new ConfigurationWriteResult([.. retire.KeyValues.OfType<Guid>().Select(Keys)], null);
        }

        var added = (TDomain)((IDataCommandWithInput)command).InputData!;
        Added.Add(added);
        return new ConfigurationWriteResult([], Keys(added.Id));
    }

    // Every row held is current and not deleted, so only the name, the id and the tenant select.
    private static bool Meets(IFilterNode node, TDomain row, Guid tenant)
    {
        if (node is FilterGroup group)
        {
            return group.Operator == LogicalOperator.Or
                ? group.Nodes.Any(child => Meets(child, row, tenant))
                : group.Nodes.All(child => Meets(child, row, tenant));
        }

        var condition = (IFilterCondition)node;
        return condition.PropertyName switch
        {
            nameof(DomainConfiguration.Name) => Equals(condition.Value, row.Name),
            nameof(DomainConfiguration.Id) => Equals(condition.Value, row.Id),
            nameof(ITenantOwnedDomainConfiguration.TenantId) => condition.Value is IEnumerable many
                ? many.Cast<object?>().Contains(tenant)
                : Equals(condition.Value, tenant),
            _ => true,
        };
    }
}
