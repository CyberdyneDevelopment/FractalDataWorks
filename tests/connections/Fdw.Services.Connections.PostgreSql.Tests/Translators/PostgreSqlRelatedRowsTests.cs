using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.PostgreSql.Tests.Translators;

/// <summary>FDW-8143: the PostgreSQL statement of a related rows condition and a gathered join.</summary>
[Collection(nameof(PostgreSqlTestCollection))]
public sealed class PostgreSqlRelatedRowsTests
{
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARelatedRowsConditionAndAGatheredJoinAreWrittenTogether()
    {
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression { Root = new RelatedRowsFilter { TargetContainerName = "Description", KeyConditions = [("Id", "ThingId")] } },
            Joins =
            [
                new JoinExpression
                {
                    TargetContainerName = "Description",
                    JoinType = "Left",
                    JoinConditions = [("Id", "ThingId")],
                    Gathered = new GatheredRows { Alias = "OwnDescription", OrderField = "Ordinal", TextField = "Text" },
                },
            ],
        };

        var translated = await new PostgreSqlQueryTranslator().Translate(query, DataSets(), NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.HasSucceeded(out var translatedValue).ShouldBeTrue(translated.CurrentMessage);
        var text = translatedValue!.CommandText;
        text.ShouldContain("string_agg(\"OwnDescriptionRows\".\"Text\", '' ORDER BY \"OwnDescriptionRows\".\"Ordinal\") AS \"OwnDescriptionText\"");
        text.ShouldContain("FROM \"catalog\".\"Description\" AS \"OwnDescriptionRows\"");
        text.ShouldContain("EXISTS (SELECT 1 FROM \"catalog\".\"Description\" AS \"Related1\" WHERE \"Related1\".\"ThingId\" = \"DataSet\".\"Id\")");
    }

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
        storage.Setup(c => c.Path).Returns(new PostgreSqlDatabasePath(string.Empty, schemaName, name));
        return container.Object;
    }
}
