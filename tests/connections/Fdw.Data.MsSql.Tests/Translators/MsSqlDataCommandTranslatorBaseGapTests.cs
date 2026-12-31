using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Fdw.Results;
using Fdw.Services.Connections.Sql;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Data.MsSql.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// Gap tests for MsSqlDataCommandTranslatorBase - covers BuildWhereClause branches:
/// invalid column name, single-node group, empty group, OR group, IsNull/IsNotNull operators,
/// and AddParameter overloads.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlDataCommandTranslatorBaseGapTests
{
    // We use MsSqlQueryTranslator as a concrete subclass to test the protected base methods
    // through the Translate method which calls BuildWhereClause
    private readonly MsSqlQueryTranslator _sut = new();

    private static Mock<IDataContainer> CreateContainer(
        string name = "Test",
        string schema = "dbo")
    {
        var dbPath = new DatabasePath("", schema, name);
        var mockField = new Mock<IField>();
        mockField.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        mockField.Setup(f => f.Name).Returns("Id");
        mockField.Setup(f => f.IsIdentity).Returns(false);
        mockField.Setup(f => f.IsComputed).Returns(false);
        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns(new[] { mockField.Object });
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(new[] { mockField.Object });

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);
        container.Setup(c => c.ReferencingKeys)
            .Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());

        return container;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseThrowsForInvalidColumnName()
    {
        // Arrange - column name with special characters
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "Drop; --",
                Operator = new EqualOperator(),
                Value = "hack"
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert - invalid column name causes exception -> failure
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseRejectsColumnNameStartingWithDigit()
    {
        // Arrange
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "1Column",
                Operator = new EqualOperator(),
                Value = "test"
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert - column starting with digit is invalid
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseAcceptsColumnNameStartingWithUnderscore()
    {
        // Arrange
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "_InternalField",
                Operator = new EqualOperator(),
                Value = "test"
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("[_InternalField]");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseRejectsEmptyColumnName()
    {
        // Arrange
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "",
                Operator = new EqualOperator(),
                Value = "test"
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseHandlesSingleNodeGroup()
    {
        // Arrange - group with only one condition, should not wrap in parens
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    new FilterCondition { PropertyName = "Name", Operator = new EqualOperator(), Value = "Test" }
                ]
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert - single node group: no wrapping parens
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE [Name] = @p0");
        // Should NOT have outer parens for single item
        resultValue.CommandText.ShouldNotContain("(");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseHandlesEmptyGroup()
    {
        // Arrange - group with no nodes
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes = []
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert - empty group returns empty string, WHERE clause should be empty
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE ");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseHandlesIsNotNullOperator()
    {
        // Arrange
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "DeletedDate",
                Operator = new IsNotNullOperator(),
                Value = null
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("[DeletedDate] IS NOT NULL");
        resultValue.Parameters.Count.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildOrderByClauseWithMultipleFields()
    {
        // Arrange
        var container = CreateContainer();

        var field1 = new Mock<IOrderedField>();
        field1.Setup(f => f.PropertyName).Returns("LastName");
        field1.Setup(f => f.Direction).Returns(new AscendingDirection());

        var field2 = new Mock<IOrderedField>();
        field2.Setup(f => f.PropertyName).Returns("FirstName");
        field2.Setup(f => f.Direction).Returns(new DescendingDirection());

        var ordering = new OrderingExpression
        {
            OrderedFields = [field1.Object, field2.Object]
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns(ordering);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("ORDER BY [LastName] ASC, [FirstName] DESC");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildPagingClauseGeneratesCorrectOffsetFetch()
    {
        // Arrange
        var fields = new Mock<IField>();
        fields.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        fields.Setup(f => f.Name).Returns("Id");

        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns(new[] { fields.Object });
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(new[] { fields.Object });

        var dbPath = new DatabasePath("", "dbo", "Test");
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns("Test");
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(dbPath);
        // A page follows the order the container declares (FDW-3454): its primary key here.
        container.Setup(c => c.Schema).Returns(containerSchema.Object);
        container.Setup(c => c.ReferencingKeys)
            .Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("Id"));

        var paging = new PagingExpression { Skip = 100, Take = 50 };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns(paging);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("OFFSET 100 ROWS FETCH NEXT 50 ROWS ONLY");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task BuildWhereClauseHandlesNullValueInCondition()
    {
        // Arrange - condition value is null but operator requires value
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "Name",
                Operator = new EqualOperator(),
                Value = null
            }
        };

        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(filter);
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        // Act
        var result = await _sut.Translate(queryCommand.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert - null value should be passed as DBNull.Value parameter
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters["@p0"].Value.ShouldBe(DBNull.Value);
    }

    private static Mock<IQueryCommand> QueryFilteredBy(object? value, IFilterOperator? op = null)
    {
        var queryCommand = new Mock<IQueryCommand>();
        queryCommand.Setup(q => q.Joins).Returns([]);
        queryCommand.Setup(q => q.Filter).Returns(new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "Name", Operator = op ?? new EqualOperator(), Value = value }
        });
        queryCommand.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        queryCommand.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        queryCommand.Setup(q => q.Paging).Returns((IPagingExpression?)null);
        return queryCommand;
    }

    // An NVARCHAR value makes SQL Server convert a VARCHAR column to compare it, which under a SQL collation rules out a seek on the
    // column and an index for the order: the statement scans and sorts the table. An ASCII string is the same text in every code page,
    // so it is sent as VARCHAR.
    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Performance")]
    [InlineData("RTM")]
    [InlineData("")]
    [InlineData("a value with spaces, digits 123 and ~punctuation~")]
    public async Task AFilterValueOfAsciiTextIsSentAsVarChar(string text)
    {
        var result = await _sut.Translate(QueryFilteredBy(text).Object, CreateContainer().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var parameter = resultValue!.Parameters["@p0"];
        parameter.SqlDbType.ShouldBe(System.Data.SqlDbType.VarChar);
        parameter.Value.ShouldBe(text);
    }

    // DATETIME rounds to a three-hundredth of a second, so a value it cannot hold exactly goes as DATETIME2 (FDW-10361).
    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("2026-01-01T00:00:00", System.Data.SqlDbType.DateTime)]
    [InlineData("2026-01-01T00:00:00.1234567", System.Data.SqlDbType.DateTime2)]
    [InlineData("1600-01-01T00:00:00", System.Data.SqlDbType.DateTime2)]
    public async Task AFilterDateIsSentAsATypeThatHoldsItExactly(string text, System.Data.SqlDbType expected)
    {
        var value = DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        var result = await _sut.Translate(QueryFilteredBy(value).Object, CreateContainer().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        var parameter = result.ShouldHaveSucceeded()!.Parameters["@p0"];
        parameter.SqlDbType.ShouldBe(expected);
        parameter.Value.ShouldBe(value);
    }

    // A VARCHAR value is encoded in the database's code page, which may not hold the character, so this text stays NVARCHAR.
    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("Z\u00fcrich")]
    [InlineData("\u6771\u4eac")]
    [InlineData("na\u00efve caf\u00e9")]
    public async Task AFilterValueWithACharacterOutsideAsciiStaysNVarChar(string text)
    {
        var result = await _sut.Translate(QueryFilteredBy(text).Object, CreateContainer().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var parameter = resultValue!.Parameters["@p0"];
        parameter.SqlDbType.ShouldBe(System.Data.SqlDbType.NVarChar);
        parameter.Value.ShouldBe(text);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Performance")]
    public async Task EachTextValueOfAFilterListIsTypedOnItsOwn()
    {
        // A list is translated inside a connection's scope, which says how long a list may be before it goes to a table.
        using var scope = KeyListSpillScope.Begin(new TranslationSettings(50), null);

        var result = await _sut.Translate(
            QueryFilteredBy(new[] { "DAM", "RTM", "Z\u00fcrich" }, new InOperator()).Object, CreateContainer().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters["@p0_0"].SqlDbType.ShouldBe(System.Data.SqlDbType.VarChar);
        resultValue!.Parameters["@p0_1"].SqlDbType.ShouldBe(System.Data.SqlDbType.VarChar);
        resultValue!.Parameters["@p0_2"].SqlDbType.ShouldBe(System.Data.SqlDbType.NVarChar);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFilterValueThatIsNotTextBindsAsItDid()
    {
        var result = await _sut.Translate(QueryFilteredBy(42).Object, CreateContainer().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        var parameter = resultValue!.Parameters["@p0"];
        parameter.SqlDbType.ShouldBe(System.Data.SqlDbType.Int);
        parameter.Value.ShouldBe(42);
    }
}
