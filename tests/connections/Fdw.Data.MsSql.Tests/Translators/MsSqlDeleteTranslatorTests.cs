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
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlDeleteTranslatorTests
{
    private readonly MsSqlDeleteTranslator _sut = new();

    private static Mock<IStorageContainer> CreateContainer(
        string name = "Customers",
        string schema = "dbo")
    {
        var dbPath = new DatabasePath("", schema, name);
        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns([]);
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([]);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);

        return container;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteWithSimpleFilter()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "Id",
                Operator = new EqualOperator(),
                Value = 42
            }
        };

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldBe("DELETE FROM [dbo].[Customers] WHERE [Id] = @p0");
        resultValue.Parameters.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteWithNoFilterAndNoAllRowsIsRefused()
    {
        // FDW-3660: a delete with no filter, no soft delete and no AllRows never reaches the server as DELETE with no WHERE.
        var container = CreateContainer();

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("AllRows()");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteWithAllRowsDeletesEveryRow()
    {
        var container = CreateContainer();

        var command = new Mock<IDeleteScopeCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);
        command.Setup(c => c.AllRows).Returns(true);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldBe("DELETE FROM [dbo].[Customers]");
        resultValue.Parameters.Count.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteWithAFilterAndAllRowsIsRefused()
    {
        var container = CreateContainer();

        var command = new Mock<IDeleteScopeCommand>();
        command.Setup(c => c.Filter).Returns(new FilterExpression { Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 1 } });
        command.Setup(c => c.AllRows).Returns(true);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("also asks for every row");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteWithAnEmptyFilterAndNoAllRowsIsRefused()
    {
        var container = CreateContainer();
        var filter = new FilterExpression { Root = null };

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("AllRows()");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteReturnsFailureForNullContainer()
    {
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 1 }
        });

        var result = await _sut.Translate(command.Object, null!, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteReturnsFailureForNonDatabasePath()
    {
        var mockPath = new Mock<IPath>();
        var mockSchema = new Mock<IContainerSchema>();
        mockSchema.Setup(s => s.Fields).Returns([]);
        mockSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([]);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Path).Returns(mockPath.Object);
        container.Setup(c => c.Schema).Returns(mockSchema.Object);

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = 1 }
        });

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateBaseOverloadReturnsFailureForNonFilterableCommand()
    {
        var container = CreateContainer();
        var genericCommand = new Mock<IDataCommand>();

        var result = await _sut.Translate(genericCommand.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateBaseOverloadDispatchesFilterableCommand()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "Id",
                Operator = new EqualOperator(),
                Value = 42
            }
        };

        var filterableCommand = new Mock<IFilterableCommand>();
        filterableCommand.Setup(c => c.Filter).Returns(filter);

        // Cast to IDataCommand to hit the base overload, which should dispatch to the typed overload
        IDataCommand dataCommand = filterableCommand.Object;
        var result = await _sut.Translate(dataCommand, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("DELETE FROM");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateDeleteWithCompoundFilter()
    {
        var container = CreateContainer();
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    new FilterCondition { PropertyName = "Status", Operator = new EqualOperator(), Value = "Inactive" },
                    new FilterCondition { PropertyName = "IsDeleted", Operator = new EqualOperator(), Value = true }
                ]
            }
        };

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlDeleteTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE ([Status] = @p0 AND [IsDeleted] = 1)");
        resultValue.Parameters.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ConstructorSetsName()
    {
        _sut.Name.ShouldBe("Delete");
    }
}
