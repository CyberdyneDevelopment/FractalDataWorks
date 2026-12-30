using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Sql;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.PostgreSql.Tests.Translators;

[Collection(nameof(PostgreSqlTestCollection))]
public sealed class PostgreSqlQueryTranslatorTests
{
    private readonly PostgreSqlQueryTranslator _sut = new();

    private static Mock<IDataContainer> CreateContainer(
        string name = "customers",
        string schema = "public",
        string database = "",
        IField[]? fields = null,
        string? declaredKey = null)
    {
        var dbPath = new PostgreSqlDatabasePath(database, schema, name);
        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns(fields ?? new[] { CreateField("id").Object });
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields ?? new[] { CreateField("id").Object });

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.As<IStorageContainer>().Setup(c => c.Name).Returns(name);
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(dbPath);

        container.Setup(c => c.Schema).Returns(containerSchema.Object);
        container.Setup(c => c.ReferencingKeys)
            .Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        container.Setup(c => c.Keys).Returns(declaredKey is null ? new List<IContainerKey>() : TestPrimaryKeys.On(declaredKey));

        return container;
    }

    private static Mock<IField> CreateField(
        string name,
        bool isIdentity = false,
        bool isComputed = false)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.IsIdentity).Returns(isIdentity);
        field.Setup(f => f.IsComputed).Returns(isComputed);
        return field;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void ConstructorSetsName()
    {
        _sut.Name.ShouldBe("Query");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateSelectFieldsUsesDoubleQuoteQuoting()
    {
        var fields = new[]
        {
            CreateField("id").Object,
            CreateField("name").Object,
            CreateField("email").Object
        };
        var container = CreateContainer(fields: fields);

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldBe("SELECT \"id\", \"name\", \"email\" FROM \"public\".\"customers\"");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateFromClauseUsesDoubleQuotedSchemaAndTable()
    {
        var container = CreateContainer(name: "orders", schema: "sales");

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("FROM \"sales\".\"orders\"");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateWhereClauseUsesDoubleQuoteQuotingAndAtParam()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "name",
                Operator = new EqualOperator(),
                Value = "Acme"
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE \"name\" = @p0");
        resultValue.Parameters.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslatePagingUsesLimitOffset()
    {
        var container = CreateContainer(fields: new[] { CreateField("id").Object }, declaredKey: "id");
        var paging = new PagingExpression { Skip = 20, Take = 10 };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns(paging);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("LIMIT 10 OFFSET 20");
        resultValue.CommandText.ShouldNotContain("FETCH NEXT");
        resultValue.CommandText.ShouldNotContain("ROWS ONLY");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslatePagingWithNoOrderingFollowsTheDeclaredKeyNotTheFirstField()
    {
        var fields = new[] { CreateField("name").Object, CreateField("email").Object };
        var container = CreateContainer(fields: fields, declaredKey: "email");
        var paging = new PagingExpression { Skip = 0, Take = 50 };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns(paging);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("ORDER BY \"email\"");
        resultValue.CommandText.ShouldNotContain("ORDER BY \"name\"");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslatePagingWithNoOrderingRefusesAContainerThatDeclaresNoKey()
    {
        // FDW-3454: the order was the first field, then "1"; a container that declares no key is refused, naming it.
        var fields = new[] { CreateField("name").Object, CreateField("email").Object };
        var container = CreateContainer(fields: fields);
        var paging = new PagingExpression { Skip = 0, Take = 50 };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns(paging);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldEndWith("-21020");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("customers");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateOrderByAscendingUsesDoubleQuoteQuoting()
    {
        var container = CreateContainer();

        var orderedField = new Mock<IOrderedField>();
        orderedField.Setup(f => f.PropertyName).Returns("created_at");
        orderedField.Setup(f => f.Direction).Returns(new AscendingDirection());

        var ordering = new OrderingExpression
        {
            OrderedFields = [orderedField.Object]
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns(ordering);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("ORDER BY \"created_at\" ASC");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateOrderByDescendingUsesDoubleQuoteQuoting()
    {
        var container = CreateContainer();

        var orderedField = new Mock<IOrderedField>();
        orderedField.Setup(f => f.PropertyName).Returns("created_at");
        orderedField.Setup(f => f.Direction).Returns(new DescendingDirection());

        var ordering = new OrderingExpression
        {
            OrderedFields = [orderedField.Object]
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns(ordering);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("ORDER BY \"created_at\" DESC");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateAndGroupFilterUsesDoubleQuoteQuoting()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    new FilterCondition { PropertyName = "name", Operator = new EqualOperator(), Value = "Acme" },
                    new FilterCondition { PropertyName = "status", Operator = new EqualOperator(), Value = "active" }
                ]
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE (\"name\" = @p0 AND \"status\" = @p1)");
        resultValue.Parameters.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateOrGroupFilterUsesDoubleQuoteQuoting()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.Or,
                Nodes =
                [
                    new FilterCondition { PropertyName = "status", Operator = new EqualOperator(), Value = "active" },
                    new FilterCondition { PropertyName = "status", Operator = new EqualOperator(), Value = "pending" }
                ]
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE (\"status\" = @p0 OR \"status\" = @p1)");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateIsNullFilterOmitsParameter()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "deleted_at",
                Operator = new IsNullOperator(),
                Value = null
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE \"deleted_at\" IS NULL");
        resultValue.Parameters.Count.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateEmptyInListEmitsFALSENotOneEqualsZero()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "id",
                Operator = new InOperator(),
                Value = Array.Empty<int>()   // empty IN list
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, new TranslationSettings(50), NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        // PG always-false predicate is FALSE, not "1 = 0"
        resultValue!.CommandText.ShouldContain("WHERE FALSE");
        resultValue.CommandText.ShouldNotContain("1 = 0");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task AKeyListTranslatedWithoutTheConnectionsScopeFailsAsAnyTranslationThatThrows()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "id",
                Operator = new InOperator(),
                Value = new[] { 1, 2, 3 }
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // A connection never translates this way (it binds its setting to its translators); a direct call stops at the scope, and the translator reports a failed translation.
        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateNonEmptyInListExpandsParams()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "id",
                Operator = new InOperator(),
                Value = new[] { 1, 2, 3 }
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // The connection translates a key list with its setting (FDW-4267); this list is within it.
        var result = await _sut.Translate(queryCommand.Object, container.Object, new TranslationSettings(50), NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("\"id\" IN (@p0_0, @p0_1, @p0_2)");
        resultValue.Parameters.Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateReturnsFailureForNullContainer()
    {
        var queryCommand = new Mock<IQueryCommand>();
        var result = await _sut.Translate(queryCommand.Object, null!, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateReturnsFailureForNonDatabasePath()
    {
        var mockPath = new Mock<IPath>();
        var mockSchema = new Mock<IContainerSchema>();
        mockSchema.Setup(s => s.Fields).Returns([]);
        mockSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([]);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Path).Returns(mockPath.Object);
        container.Setup(c => c.Schema).Returns(mockSchema.Object);

        var queryCommand = new Mock<IQueryCommand>();
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateReturnsFailureForNonQueryCommand()
    {
        var container = CreateContainer();
        var genericCommand = new Mock<IDataCommand>();

        var result = await _sut.Translate(genericCommand.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateWithNoFieldsAndNoProjectionFailsLoud()
    {
        var container = CreateContainer(fields: []);
        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateSelectDoesNotEmitSelectStar()
    {
        var fields = new[] { CreateField("id").Object, CreateField("name").Object };
        var container = CreateContainer(fields: fields);

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldNotContain("SELECT *");
    }

    // A joined read (FDW-4991): ordered by qualified columns and paged, or refused when it pages with no order.
    private static QueryCommand<object> JoinedRead(IOrderingExpression? ordering, IPagingExpression? paging) => new()
    {
        Joins = [new JoinExpression { TargetContainerName = "customers", JoinType = "INNER", JoinConditions = [("customer_code", "code")] }],
        Ordering = ordering,
        Paging = paging,
    };

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW4991")]
    public async Task AJoinedReadOrdersByQualifiedColumnsAndPages()
    {
        var ordering = new OrderingExpression
        {
            OrderedFields =
            [
                new OrderedField { PropertyName = "customers.name", Direction = SortDirections.Descending },
                new OrderedField { PropertyName = "id", Direction = SortDirections.Ascending },
            ],
        };

        var result = await _sut.Translate(
            JoinedRead(ordering, new PagingExpression { Skip = 4, Take = 2 }), CreateContainer("orders").Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.CommandText.ShouldEndWith("ORDER BY \"customers\".\"name\" DESC, \"orders\".\"id\" ASC LIMIT 2 OFFSET 4");
    }

    // A store that holds the queried container and no other, so no path of it holds the container a join names (FDW-8945).
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinByNameToAContainerNoPathOfTheStoreHoldsIsWrittenByNameAsInFdw180()
    {
        var orders = CreateContainer("orders");
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Containers).Returns([orders.Object]);
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns("Store");
        store.Setup(s => s.Paths).Returns([path.Object]);
        path.Setup(p => p.Store).Returns(store.Object);
        orders.Setup(c => c.Parent).Returns(path.Object);

        var result = await _sut.Translate(JoinedRead(null, null), orders.Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var translated).ShouldBeTrue(result.CurrentMessage);
        translated.ShouldNotBeNull("the translation states no command").CommandText.ShouldContain("JOIN \"public\".\"customers\" ON", Case.Sensitive);
    }

    // A store whose paths "sales" (schema sales) and "tmp" (schema tmp) each hold a container named customers, with orders in "sales": a name alone does not say which (FDW-8945).
    private static Mock<IDataContainer> TwoPathsHoldCustomers()
    {
        var orders = CreateContainer(name: "orders", schema: "sales");
        var salesCustomers = CreateContainer(name: "customers", schema: "sales");
        var tmpCustomers = CreateContainer(name: "customers", schema: "tmp");
        var sales = new Mock<IDataNodePath>();
        sales.Setup(p => p.Name).Returns("sales");
        sales.Setup(p => p.Containers).Returns([orders.Object, salesCustomers.Object]);
        var tmp = new Mock<IDataNodePath>();
        tmp.Setup(p => p.Name).Returns("tmp");
        tmp.Setup(p => p.Containers).Returns([tmpCustomers.Object]);
        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns("Store");
        store.Setup(s => s.Paths).Returns([sales.Object, tmp.Object]);
        sales.Setup(p => p.Store).Returns(store.Object);
        tmp.Setup(p => p.Store).Returns(store.Object);
        orders.Setup(c => c.Parent).Returns(sales.Object);
        salesCustomers.Setup(c => c.Parent).Returns(sales.Object);
        tmpCustomers.Setup(c => c.Parent).Returns(tmp.Object);
        return orders;
    }

    private static QueryCommand<object> JoinedTo(string target, string? pathName) => new()
    {
        Joins = [new JoinExpression { TargetContainerName = target, TargetPathName = pathName, JoinType = "Inner", JoinConditions = [("customer_code", "code")] }],
    };

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    [InlineData("sales", "\"sales\".\"customers\"")]
    [InlineData("tmp", "\"tmp\".\"customers\"")]
    public async Task AJoinThatStatesThePathOfItsTargetReadsTheContainerOfThatPath(string pathName, string table)
    {
        var result = await _sut.Translate(JoinedTo("customers", pathName), TwoPathsHoldCustomers().Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var translated).ShouldBeTrue(result.CurrentMessage);
        translated.ShouldNotBeNull("the translation states no command").CommandText.ShouldContain($"INNER JOIN {table} ON", Case.Sensitive);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinThatStatesAPathThatHoldsNoSuchContainerIsRefusedWithThePathsThatDo()
    {
        var result = await _sut.Translate(JoinedTo("customers", "nowhere"), TwoPathsHoldCustomers().Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => string.Equals(message.Code, "CMDDATA-22042", StringComparison.Ordinal));
        var refusal = result.CurrentMessage.ShouldNotBeNull("the refusal states no message");
        refusal.ShouldContain("'nowhere'");
        refusal.ShouldContain("[sales, tmp]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW8945")]
    public async Task AJoinWhoseTargetHasTheNameOfTheQueriedContainerIsRefusedByName()
    {
        var result = await _sut.Translate(JoinedTo("orders", "sales"), TwoPathsHoldCustomers().Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => string.Equals(message.Code, "CMDDATA-22040", StringComparison.Ordinal));
    }

    private static readonly (string LeftField, string RightField)[] ThreePairs = [("customer_code", "code"), ("region", "home_region"), ("year", "joined_year")];

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW6809")]
    [InlineData(2, "INNER JOIN \"public\".\"customers\" ON \"orders\".\"customer_code\" = \"customers\".\"code\" AND \"orders\".\"region\" = \"customers\".\"home_region\"")]
    [InlineData(3, "INNER JOIN \"public\".\"customers\" ON \"orders\".\"customer_code\" = \"customers\".\"code\" AND \"orders\".\"region\" = \"customers\".\"home_region\" AND \"orders\".\"year\" = \"customers\".\"joined_year\"")]
    public async Task AJoinOfSeveralPairsIsOneJoinWithEveryConditionAnded(int pairs, string clause)
    {
        var query = new QueryCommand<object>
        {
            Joins = [new JoinExpression { TargetContainerName = "customers", JoinType = "Inner", JoinConditions = [.. ThreePairs.Take(pairs)] }],
        };

        var result = await _sut.Translate(query, CreateContainer("orders").Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var sql = resultValue!.CommandText;
        sql.ShouldContain(clause, Case.Sensitive);
        sql.Split("JOIN").Length.ShouldBe(2, "one join, however many pairs");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW6809")]
    public async Task AChainedJoinOfPairsQualifiesEveryLeftColumnWithTheContainerItContinuesFrom()
    {
        var query = new QueryCommand<object>
        {
            Joins =
            [
                new JoinExpression { TargetContainerName = "customers", JoinType = "Inner", JoinConditions = [.. ThreePairs.Take(2)] },
                new JoinExpression { SourceContainerName = "customers", TargetContainerName = "regions", JoinType = "Left", JoinConditions = [("region_code", "code"), ("country", "country_code")] },
            ],
        };

        var result = await _sut.Translate(query, CreateContainer("orders").Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.CommandText.ShouldContain(
            "LEFT JOIN \"public\".\"regions\" ON \"customers\".\"region_code\" = \"regions\".\"code\" AND \"customers\".\"country\" = \"regions\".\"country_code\"", Case.Sensitive);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW6809")]
    [InlineData("Cross", 2)]
    [InlineData("Inner", 0)]
    public async Task AJoinWhoseConditionsDoNotFitItsTypeIsRefused(string joinType, int pairs)
    {
        var query = new QueryCommand<object>
        {
            Joins = [new JoinExpression { TargetContainerName = "customers", JoinType = joinType, JoinConditions = [.. ThreePairs.Take(pairs)] }],
        };

        var result = await _sut.Translate(query, CreateContainer("orders").Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => string.Equals(message.Code, "CMDDATA-22032", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW4991")]
    public async Task APagedJoinThatStatesNoOrderIsRefused()
    {
        var result = await _sut.Translate(
            JoinedRead(null, new PagingExpression { Skip = 0, Take = 2 }), CreateContainer("orders").Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
    }
}
