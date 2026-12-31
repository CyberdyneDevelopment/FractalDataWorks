using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Results;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>FDW-8143: the SQL Server statements of a related rows condition, in a query and its count, and of a gathered join.</summary>
public sealed class MsSqlRelatedRowsTests
{
    private static RelatedRowsFilter Described(IFilterNode? inner = null, bool negated = false) => new()
    {
        TargetContainerName = "Description",
        KeyConditions = [("Id", "ThingId")],
        TargetFilter = inner,
        Negated = negated,
    };

    private static async Task<Result<Microsoft.Data.SqlClient.SqlCommand>> Translate(QueryCommand<Dictionary<string, object?>> query) =>
        await new MsSqlQueryTranslator().Translate(query, DataSets(), NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARelatedRowsConditionIsAnExistenceTestMatchedToTheQueriedRow()
    {
        var nested = new RelatedRowsFilter
        {
            TargetContainerName = "Description",
            KeyConditions = [("ThingId", "ThingId")],
            Negated = true,
        };

        var translated = await Translate(new QueryCommand<Dictionary<string, object?>> { Filter = new FilterExpression { Root = Described(nested) } });

        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);
        translatedValue!.CommandText.ShouldContain(
            "EXISTS (SELECT 1 FROM [catalog].[Description] AS [Related1] WHERE [Related1].[ThingId] = [DataSet].[Id] AND NOT EXISTS (SELECT 1 FROM " +
            "[catalog].[Description] AS [Related2] WHERE [Related2].[ThingId] = [Related1].[ThingId]))");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheCountCarriesTheRelatedRowsCondition()
    {
        var translated = await Translate(new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = Described() },
            Aggregation = new AggregationExpression { GroupByFields = [], Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { ["Total"] = "COUNT(*)" } },
        });

        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);
        translatedValue!.CommandText.ShouldContain("COUNT(*)");
        translatedValue.CommandText.ShouldContain("EXISTS (SELECT 1 FROM [catalog].[Description] AS [Related1]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AGatheredJoinJoinsOneRowOfOrderedTextAndItsPartNumbersForEachThing()
    {
        var translated = await Translate(new QueryCommand<Dictionary<string, object?>> { Joins = [Gathered("Left")] });

        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);
        var text = translatedValue!.CommandText;
        text.ShouldContain("STRING_AGG(CAST([OwnDescriptionRows].[Text] AS NVARCHAR(MAX)), N'') WITHIN GROUP (ORDER BY [OwnDescriptionRows].[Ordinal]) AS [OwnDescriptionText]");
        text.ShouldContain("COUNT(DISTINCT [OwnDescriptionRows].[Ordinal]) AS [OwnDescriptionDistinct]");
        text.ShouldContain("GROUP BY [OwnDescriptionRows].[ThingId]) AS [OwnDescription] ON [DataSet].[Id] = [OwnDescription].[ThingId]");
        text.ShouldContain("[OwnDescription].[OwnDescriptionText] AS [OwnDescriptionText]");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AGatheredJoinUnderAnotherJoinTypeIsRefused()
    {
        var translated = await Translate(new QueryCommand<Dictionary<string, object?>> { Joins = [Gathered("Right")] });

        translated.IsFailure.ShouldBeTrue();
        translated.Messages[^1].Code.ShouldBe("CMDDATA-22038");
    }

    private static JoinExpression Gathered(string joinType) => new()
    {
        TargetContainerName = "Description",
        JoinType = joinType,
        JoinConditions = [("Id", "ThingId")],
        Gathered = new GatheredRows { Alias = "OwnDescription", OrderField = "Ordinal", TextField = "Text" },
    };

    // The data set table with the description table in its store, as the related rows condition and the gathered join resolve it.
    private static IDataContainer DataSets()
    {
        var path = new Mock<IDataNodePath>();
        var store = new Mock<IDataStore>();
        var dataSets = Container("DataSet", "data", path.Object, "Id", "Name");
        var descriptions = Container("Description", "catalog", path.Object, "ThingId", "Text");
        path.Setup(p => p.Store).Returns(store.Object);
        path.Setup(p => p.Containers).Returns([dataSets, descriptions]);
        store.Setup(s => s.Paths).Returns([path.Object]);
        return dataSets;
    }

    private static IDataContainer Container(string name, string schemaName, IDataNodePath parent, params string[] columns)
    {
        var fields = columns.Select(column =>
        {
            var field = new Mock<IField>();
            // With a filter, the translator reads each field's type to refuse a value a date column cannot be compared with.
            field.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
            field.Setup(f => f.Name).Returns(column);
            return field.Object;
        }).ToArray();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Parent).Returns(parent);
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        var storage = container.As<IStorageContainer>();
        storage.Setup(c => c.Name).Returns(name);
        storage.Setup(c => c.Path).Returns(new DatabasePath(null, schemaName, name));
        return container.Object;
    }
}
