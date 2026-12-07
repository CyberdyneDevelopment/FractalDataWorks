using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Moq;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The store behind DomainMemberPage.feature: a real domain provider over domain rows held in memory, read as production reads them. It filters the rows by
/// the name and Id conditions a command carries, orders them by name and pages them; the description service is stood in for.
/// </summary>
internal sealed class MemberPageStore
{
    internal const string StoreName = "PlatformConfiguration";
    internal const string SchemaName = "things";
    internal const string TableName = "Thing";
    private const string ImplementationName = "Plain";
    // An implementation name no provider is registered under, as a kind a host no longer runs would be (FDW-8360).
    private const string UnattachedImplementationName = "Gone";
    private const string TextColumn = "Text";
    private const string BrokenColumn = "Broken";

    private readonly List<Held> _held = [];

    internal MemberPageStore(bool leavesOutUnattached = false)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(provider => provider.KeyChunkSize).Returns(100);
        gateways.Setup(provider => provider.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(Gateway()));
        Provider = leavesOutUnattached
            ? new TolerantPagedMemberConfigurationProvider(gateways.Object, Descriptions())
            : new PagedMemberConfigurationProvider(gateways.Object, Descriptions());
        Provider.Register(ImplementationName, Implementations());
    }

    internal PagedMemberConfigurationProvider Provider { get; }

    internal List<Guid> Ids => [.. _held.Select(held => held.Id)];

    internal void Hold(string name, string? description) => _held.Add(new Held(Guid.NewGuid(), name, description));

    internal void BreakDescription(string name) => Member(name).Broken = true;

    internal void LoseImplementation(string name) => Member(name).WithoutImplementation = true;

    internal void LeaveUnattached(string name) => Member(name).Unattached = true;

    internal void DeleteAfterRowsAreRead(string name) => Member(name).DeletedAfterRead = true;

    private Held Member(string name) => _held.Single(held => string.Equals(held.Name, name, StringComparison.Ordinal));

    private IConfigurationGateway Gateway()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([DataStore()]);
        gateway
            .Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                GenericResult<IEnumerable<DomainConfiguration>>.Success(Paged(command).Select(held => held.Row(held.Unattached ? UnattachedImplementationName : ImplementationName)).ToList()));
        gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) =>
                GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                    command is IQueryCommand { Aggregation: not null }
                        ? [new Dictionary<string, object?>(StringComparer.Ordinal) { [ConfigurationCommandBase<DomainConfiguration>.CountColumn] = Matching(command).Count }]
                        : Paged(command).Select(Joined).ToList()));
        return gateway.Object;
    }

    private static Dictionary<string, object?> Joined(Held held) => new(StringComparer.Ordinal)
    {
        [nameof(DomainConfiguration.Id)] = held.Id,
        [nameof(DomainConfiguration.Name)] = held.Name,
        [nameof(DomainConfiguration.Domain)] = TableName,
        [nameof(DomainConfiguration.Implementation)] = held.Unattached ? UnattachedImplementationName : ImplementationName,
        [TextColumn] = held.Description,
        [BrokenColumn] = held.Broken,
    };

    private List<Held> Matching(IDataCommand command)
    {
        var conditions = command is IQueryCommand { Filter.Root: { } root } ? Conditions(root).ToList() : [];
        return [.. _held
            .Where(held => conditions.TrueForAll(condition => Matches(held, condition)))
            .OrderBy(held => held.Name, StringComparer.Ordinal)];
    }

    private IEnumerable<Held> Paged(IDataCommand command)
    {
        var matching = Matching(command);
        return command is IQueryCommand { Paging: { Take: { } take } paging } ? matching.Skip(paging.Skip).Take(take) : matching;
    }

    // The name and Id conditions are the ones the rows here can answer; the version conditions hold for every row held.
    private static bool Matches(Held held, FilterCondition condition) => condition.PropertyName switch
    {
        nameof(DomainConfiguration.Name) => held.Name.Contains(Convert.ToString(condition.Value, CultureInfo.InvariantCulture) ?? string.Empty, StringComparison.OrdinalIgnoreCase),
        nameof(DomainConfiguration.Id) => condition.Value switch
        {
            Guid id => held.Id == id,
            IEnumerable<object?> wanted => wanted.Contains(held.Id),
            _ => false,
        },
        _ => true,
    };

    private static IEnumerable<FilterCondition> Conditions(IFilterNode node) => node switch
    {
        FilterCondition condition => [condition],
        FilterGroup group => group.Nodes.SelectMany(Conditions),
        _ => [],
    };

    private IImplementationConfigurationProvider<IPagedMemberConfiguration> Implementations()
    {
        var implementations = new Mock<IImplementationConfigurationProvider<IPagedMemberConfiguration>>();
        implementations
            .Setup(p => p.GetSet(It.IsAny<IEnumerable<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<Guid> ids, int _, CancellationToken _) =>
            {
                var wanted = ids.ToList();
                var found = _held
                    .Where(held => wanted.Contains(held.Id) && !held.WithoutImplementation && !held.DeletedAfterRead)
                    .ToDictionary(held => held.Id, held => (IPagedMemberConfiguration)new PagedMemberConfiguration { Id = held.Id, Name = held.Name });

                // A delete that lands between the read of the page's rows and the read of their implementations.
                _held.RemoveAll(held => held.DeletedAfterRead);
                return GenericResult<IReadOnlyDictionary<Guid, IPagedMemberConfiguration>>.Success(found);
            });
        return implementations.Object;
    }

    private static IDescriptionQueries Descriptions()
    {
        var queries = new Mock<IDescriptionQueries>();
        queries
            .Setup(q => q.Matching(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<DomainSearch>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IFilterNode>>.Success([]));
        // A read of members by their ids joins no description to the rows, so it reads each one's own text in a query of its own (FDW-8360).
        queries
            .Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));
        queries
            .Setup(q => q.OwnText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IJoinExpression>.Success(new JoinExpression
            {
                TargetContainerName = "Description",
                JoinType = "Left",
                JoinConditions = [(nameof(DomainConfiguration.Id), "ThingId")],
            }));
        queries
            .Setup(q => q.Take(It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<IJoinExpression>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Action<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyDictionary<string, object?> row, IJoinExpression _, string _, Guid _, Action<string> take, CancellationToken _) =>
            {
                if (row[BrokenColumn] is true)
                    return GenericResult.Failure(new GenericMessage($"broken parts of {row[nameof(DomainConfiguration.Name)]}"));
                if (row[TextColumn] is string text)
                    take(text);
                return GenericResult.Success();
            });
        return queries.Object;
    }

    private static IDataStore DataStore()
    {
        var field = new Mock<IDataField>();
        field.SetupGet(f => f.Name).Returns(nameof(DomainConfiguration.Id));
        var keyField = new Mock<IContainerKeyField>();
        keyField.SetupGet(k => k.LocalField).Returns(field.Object);
        var key = new Mock<IContainerKey>();
        key.SetupGet(k => k.KeyFields).Returns([keyField.Object]);
        var container = new Mock<IDataContainer>();
        container.SetupGet(c => c.Name).Returns(TableName);
        container.SetupGet(c => c.Keys).Returns([key.Object]);
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container(TableName)).Returns(GenericResult<IDataContainer>.Success(container.Object));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(StoreName);
        store.Setup(s => s.Path(SchemaName)).Returns(GenericResult<IDataNodePath>.Success(path.Object));
        return store.Object;
    }

    private sealed class Held(Guid id, string name, string? description)
    {
        internal Guid Id { get; } = id;

        internal string Name { get; } = name;

        internal string? Description { get; } = description;

        internal bool Broken { get; set; }

        internal bool WithoutImplementation { get; set; }

        internal bool Unattached { get; set; }

        internal bool DeletedAfterRead { get; set; }

        internal DomainConfiguration Row(string implementation) => new() { Id = Id, Name = Name, Domain = TableName, Implementation = implementation };
    }
}
