using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Etl.Graphs.Building;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// What a conversion builds agrees with the component catalogue (FDW-8882): every component of the Graph data set a Compound or Federated data set converts to states
/// only settings its component type takes, which is the judgment the validate route and every save of a Graph data set make (FDW-5442). Before FDW-8882 the
/// conversion gave the UnionAll component a batch size its type does not take, and a Federated union was refused DATA-21414.
/// </summary>
public sealed class DataSetConversionSettingsAgreementTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>> NoChains =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<AttachedFieldTransformation>>>();

    private static DataSetSourceConfiguration Source(string name, string dataStore, params (string Logical, string Physical)[] mappings) => new()
    {
        Name = name,
        SourceName = name,
        SourceKind = "DataStore",
        DataStoreName = dataStore,
        PathValue = "dbo",
        ContainerName = name,
        Mappings = [.. mappings.Select(m => new DataSetFieldMappingConfiguration { Id = Guid.CreateVersion7(), Name = m.Logical, LogicalFieldName = m.Logical, PhysicalFieldName = m.Physical })],
    };

    private static FederatedDataSetConfiguration Union() => new()
    {
        Name = "AllOrders",
        Implementation = "Federated",
        Fields = [new DataSetFieldConfiguration { Name = "OrderId", Ordinal = 0 }],
        Sources = [Source("Current", "Sales", ("OrderId", "id")), Source("Archive", "Archive", ("OrderId", "order_no"))],
        SourceCombination = "Union",
    };

    private static FederatedDataSetConfiguration Join() => new()
    {
        Name = "OrderCustomers",
        Implementation = "Federated",
        Fields = [new DataSetFieldConfiguration { Name = "OrderId", Ordinal = 0 }, new DataSetFieldConfiguration { Name = "CustomerName", Ordinal = 1 }],
        Sources = [Source("Orders", "Sales", ("OrderId", "order_id"), ("CustomerCode", "customer_code")), Source("Customers", "Crm", ("CustomerCode", "code"), ("CustomerName", "name"))],
        SourceCombination = "Join",
        Joins =
        [
            new DataSetJoinConfiguration
            {
                Ordinal = 0,
                LeftSourceName = "Orders",
                RightSourceName = "Customers",
                JoinType = "Inner",
                Columns = [new DataSetJoinColumnConfiguration { LeftFieldName = "CustomerCode", RightFieldName = "CustomerCode" }],
            },
        ],
    };

    public static TheoryData<string> Bodies() => ["a union", "a join"];

    [Theory]
    [MemberData(nameof(Bodies))]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8882")]
    public void EveryComponentAConversionBuildsStatesOnlySettingsItsComponentTypeTakes(string body)
    {
        IJoinedDataSetConfiguration stored = body == "a union" ? Union() : Join();

        var converted = JoinedToGraph.Convert(stored, 100, NoChains, NullLogger.Instance);

        converted.IsSuccess.ShouldBeTrue(converted.CurrentMessage);
        var components = converted.ShouldHaveSucceeded().ShouldNotBeNull().Components;
        components.ShouldNotBeEmpty();
        foreach (var component in components)
        {
            ComponentSettings.Problems(GraphDataSetPipelineComponents.Write(component)).Select(problem => problem.Reason).ShouldBeEmpty(
                $"{body}: the component '{component.Name}' of type {component.ComponentType} states what its type does not take");
        }
    }
}
