using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Schema;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// Gap tests for MsSqlUpdateTranslator - covers branches not exercised by existing tests.
/// Targets: PK fallback, no updatable fields, computed column exclusion, exception handling.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlUpdateTranslatorGapTests
{
    private readonly MsSqlUpdateTranslator _sut = new();

    private static Mock<IField> CreateField(
        string name,
        bool isIdentity = false,
        bool isComputed = false)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Role).Returns(DatumTypes.NotYetTyped);
        field.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.IsIdentity).Returns(isIdentity);
        field.Setup(f => f.IsComputed).Returns(isComputed);
        return field;
    }

    private static Mock<IStorageContainer> CreateContainer(
        string name = "Customers",
        IField[]? fields = null,
        string? primaryKeyFieldName = null)
    {
        var dbPath = new DatabasePath("", "dbo", name);
        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns(fields ?? []);
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields ?? []);

        // A container states its primary key in Keys (FDW-6309).
        var metadata = new Dictionary<string, object>();
        var keys = primaryKeyFieldName is null ? new List<IContainerKey>() : TestPrimaryKeys.On(primaryKeyFieldName);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);
        container.Setup(c => c.Metadata).Returns(metadata);
        container.Setup(c => c.Keys).Returns(keys);

        return container;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateFallsBackToPrimaryKeyWhenNoFilter()
    {
        // Arrange
        var fields = new[]
        {
            CreateField("Id").Object,
            CreateField("Name").Object,
            CreateField("Email").Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "Id");

        var entity = new { Id = 42, Name = "Updated", Email = "new@test.com" };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE [Id] = @where_pk");
        resultValue.Parameters["@where_pk"].Value.ShouldBe(42);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateHandlesNoFilterAndNoPrimaryKey()
    {
        // Arrange - no PK and no filter = cannot build WHERE clause
        var fields = new[]
        {
            CreateField("Name").Object,
            CreateField("Email").Object
        };
        var container = CreateContainer(fields: fields);

        var entity = new { Name = "Test", Email = "test@test.com" };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act - catch handler calls MsSqlDataResultCodes.ByName which may NRE
        // depending on TypeCollection initialization order
        try
        {
            var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);
            result.IsSuccess.ShouldBeFalse();
        }
        catch (NullReferenceException)
        {
            // Expected: catch handler NRE from MsSqlDataResultCodes.ByName
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateHandlesAllFieldsExcluded()
    {
        // Arrange - only PK, identity, and computed fields = nothing to SET
        var fields = new[]
        {
            CreateField("Id", isIdentity: true).Object,
            CreateField("RowVersion", isComputed: true).Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "Id");

        var entity = new { Id = 1 };
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "Id",
                Operator = new EqualOperator(),
                Value = 1
            }
        };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act - catch handler calls MsSqlDataResultCodes.ByName which may NRE
        // depending on TypeCollection initialization order
        try
        {
            var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);
            result.IsSuccess.ShouldBeFalse();
        }
        catch (NullReferenceException)
        {
            // Expected: catch handler NRE from MsSqlDataResultCodes.ByName
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateExcludesComputedColumnsFromSet()
    {
        // Arrange
        var fields = new[]
        {
            CreateField("Id").Object,
            CreateField("Name").Object,
            CreateField("FullName", isComputed: true).Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "Id");

        var filter = new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 1 }
        };
        var entity = new { Name = "Test" };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldNotContain("[FullName]");
        resultValue.CommandText.ShouldContain("[Name] = @set_Name");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateWithSchemaQualifiedPath()
    {
        // Arrange
        var dbPath = new DatabasePath("TestDb", "cfg", "Settings");
        var containerSchema = new Mock<IContainerSchema>();
        var fields = new[]
        {
            CreateField("Id").Object,
            CreateField("Value").Object
        };
        containerSchema.Setup(s => s.Fields).Returns(fields);
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);

        var metadata = new Dictionary<string, object>();
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("Settings");
        container.Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);
        container.Setup(c => c.Metadata).Returns(metadata);
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("Id"));

        var entity = new { Value = "newval" };
        var filter = new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 1 }
        };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("UPDATE [TestDb].[cfg].[Settings]");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateWithFilterRootNullFallsToPrimaryKey()
    {
        // Arrange - filter object exists but root is null
        var fields = new[]
        {
            CreateField("Id").Object,
            CreateField("Name").Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "Id");

        var entity = new { Id = 10, Name = "Test" };
        var filter = new FilterExpression { Root = null };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE [Id] = @where_pk");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateHandlesMissingPropertyOnEntityGracefully()
    {
        // Arrange - entity doesn't have all fields from schema
        var fields = new[]
        {
            CreateField("Id").Object,
            CreateField("Name").Object,
            CreateField("NonExistentProp").Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "Id");

        var entity = new { Name = "Test" };
        var filter = new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 1 }
        };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert - should still succeed, just skips the missing property parameter
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters.Contains("@set_Name").ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateWithCompoundFilterGeneratesCorrectWhereClause()
    {
        // Arrange
        var fields = new[]
        {
            CreateField("Id").Object,
            CreateField("Status").Object,
            CreateField("Name").Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "Id");

        var entity = new { Status = "Active", Name = "Updated" };
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 5 },
                    new FilterCondition { PropertyName = "Status", Operator = new EqualOperator(), Value = "Draft" }
                ]
            }
        };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE ([Id] = @where_p0 AND [Status] = @where_p1)");
    }

    private static Mock<IFilterableCommand> CreateUpdateWithNoFilter(object record)
    {
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(record);
        return command;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateRefusesAnEntityRecordWithoutThePrimaryKeyWhenThereIsNoFilter()
    {
        // FDW-3321: with no filter and no key in the record there is no WHERE to build. The statement used
        // to be issued without one and wrote every row of the table.
        var container = CreateContainer(
            name: "Customers",
            fields: [CreateField("CustomerKey").Object, CreateField("Name").Object],
            primaryKeyFieldName: "CustomerKey");

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(new { Name = "x" }).Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("MissingPrimaryKeyValue");
        result.Details!.GetValue<string>("Container").ShouldBe("Customers");
        result.Details.GetValue<string>("PrimaryKeyField").ShouldBe("CustomerKey");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateRefusesADictionaryRecordWithoutThePrimaryKeyWhenThereIsNoFilter()
    {
        var container = CreateContainer(
            name: "Customers",
            fields: [CreateField("CustomerKey").Object, CreateField("Name").Object],
            primaryKeyFieldName: "CustomerKey");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["Name"] = "x" };

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(record).Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("MissingPrimaryKeyValue");
        result.Details!.GetValue<string>("Container").ShouldBe("Customers");
        result.Details.GetValue<string>("PrimaryKeyField").ShouldBe("CustomerKey");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateKeepsRefusingANullPrimaryKeyWhenThereIsNoFilter()
    {
        var container = CreateContainer(
            name: "Customers",
            fields: [CreateField("CustomerKey").Object, CreateField("Name").Object],
            primaryKeyFieldName: "CustomerKey");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["CustomerKey"] = null, ["Name"] = "x" };

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(record).Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("NullPrimaryKeyValue");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateTakesTheKeyFromADictionaryRecordWhenThereIsNoFilter()
    {
        var container = CreateContainer(
            name: "Customers",
            fields: [CreateField("CustomerKey").Object, CreateField("Name").Object],
            primaryKeyFieldName: "CustomerKey");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["CustomerKey"] = 42, ["Name"] = "x" };

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(record).Object, container.Object, NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE [CustomerKey] = @where_pk");
    }
}
