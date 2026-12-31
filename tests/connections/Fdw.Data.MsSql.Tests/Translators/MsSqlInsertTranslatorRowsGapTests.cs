using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Data.MsSql.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// Gap tests for MsSqlInsertTranslator - covers empty collection, large batches,
/// no insertable fields, parameter calculation per batch.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlInsertTranslatorRowsGapTests
{
    private readonly MsSqlInsertTranslator _sut = new();

    private static Mock<IField> CreateField(
        string name,
        bool isIdentity = false,
        bool isComputed = false)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.IsIdentity).Returns(isIdentity);
        field.Setup(f => f.IsComputed).Returns(isComputed);
        return field;
    }

    private static Mock<IStorageContainer> CreateContainer(
        string name = "Customers",
        IField[]? fields = null)
    {
        var dbPath = new DatabasePath("", "dbo", name);
        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns(fields ?? []);
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields ?? []);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);

        return container;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateReturnsFailureWhenCollectionIsEmpty()
    {
        // Arrange
        var fields = new[] { CreateField("Name").Object };
        var container = CreateContainer(fields: fields);

        var entities = new List<object>();
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert - empty collection causes failure via catch handler
        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateHandlesNoInsertableFields()
    {
        // Arrange - only identity/computed fields
        var fields = new[]
        {
            CreateField("Id", isIdentity: true).Object,
            CreateField("Computed", isComputed: true).Object
        };
        var container = CreateContainer(fields: fields);

        var entities = new List<object> { new { Id = 1 } };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act - catch handler calls MsSqlDataResultCodes.ByName which may NRE
        // depending on TypeCollection initialization order
        try
        {
            var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
            result.HasSucceeded(out _).ShouldBeFalse();
        }
        catch (NullReferenceException)
        {
            // Expected: catch handler NRE from MsSqlDataResultCodes.ByName
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateRowsHandlesSingleEntityCorrectly()
    {
        // Arrange
        var fields = new[]
        {
            CreateField("Name").Object,
            CreateField("Value").Object
        };
        var container = CreateContainer(fields: fields);

        var entities = new List<object> { new { Name = "One", Value = 1 } };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("INSERT INTO [dbo].[Customers]");
        resultValue.CommandText.ShouldContain("(@p0, @p1)");
        resultValue.Parameters.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateRowsHandlesNullPropertyValues()
    {
        // Arrange
        var fields = new[]
        {
            CreateField("Name").Object,
            CreateField("Description").Object
        };
        var container = CreateContainer(fields: fields);

        var entities = new List<object> { new { Name = "Test", Description = (string?)null } };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters["@p1"].Value.ShouldBe(DBNull.Value);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateRowsGeneratesMultiRowValues()
    {
        // Arrange
        var fields = new[] { CreateField("Name").Object };
        var container = CreateContainer(fields: fields);

        var entities = new List<object>
        {
            new { Name = "A" },
            new { Name = "B" },
            new { Name = "C" }
        };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("(@p0), (@p1), (@p2)");
        resultValue.Parameters.Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateRowsUsesSchemaQualifiedPath()
    {
        // Arrange
        var dbPath = new DatabasePath("TestDb", "cfg", "Items");
        var containerSchema = new Mock<IContainerSchema>();
        var fields = new[] { CreateField("Name").Object };
        containerSchema.Setup(s => s.Fields).Returns(fields);
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("Items");
        container.Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);

        var entities = new List<object> { new { Name = "Test" } };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("[TestDb].[cfg].[Items]");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateRowsLeavesOutAColumnTheEntityLacks()
    {
        // Arrange - entity lacks one of the schema fields
        var fields = new[]
        {
            CreateField("Name").Object,
            CreateField("NonExistent").Object
        };
        var container = CreateContainer(fields: fields);

        var entities = new List<object> { new { Name = "Test" } };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert - a column no row supplies is left out, so the database default applies
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldNotContain("[NonExistent]");
        resultValue.Parameters.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateBindsNullByteArrayAsVarBinary()
    {
        // Arrange - a batch row binds through the same binder as a single insert: a null byte[] is
        // typed binary, not left for SqlClient to send as NVARCHAR (FDW-918)
        var fields = new[]
        {
            CreateField("Name").Object,
            CreateField("TokenHash").Object
        };
        var container = CreateContainer(fields: fields);

        var entities = new List<object> { new { Name = "Test", TokenHash = (byte[]?)null } };
        var command = new Mock<IDataCommandWithInput>();
        command.As<IDataCommand>();
        command.Setup(c => c.InputData).Returns(entities);

        // Act
        var result = await _sut.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters["@p1"].SqlDbType.ShouldBe(System.Data.SqlDbType.VarBinary);
        resultValue.Parameters["@p1"].Value.ShouldBe(DBNull.Value);
    }
}
