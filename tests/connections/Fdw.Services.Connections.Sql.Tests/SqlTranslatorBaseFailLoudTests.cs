using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Fdw.Results;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Sql.Tests;

/// <summary>
/// Proves the fail-loud contract of the shared base:
/// when a concrete per-command translator receives a container whose Path is NOT an IDatabasePath,
/// it must return a structured failure — never a default dialect, never an exception bubble.
/// Uses MsSqlQueryTranslator as the in-process concrete translator.
/// </summary>
[Collection(nameof(SqlTranslatorTestCollection))]
public sealed class SqlTranslatorBaseFailLoudTests
{
    private readonly MsSqlQueryTranslator _sut = new();

    private static Mock<IStorageContainer> CreateContainerWithNonDatabasePath()
    {
        var nonDbPath = new Mock<IPath>();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns([]);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([]);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Path).Returns(nonDbPath.Object);
        container.Setup(c => c.Schema).Returns(schema.Object);
        return container;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateReturnsFailureWhenContainerPathIsNotIDatabasePath()
    {
        var container = CreateContainerWithNonDatabasePath();
        var command = new Mock<IQueryCommand>();
        command.Setup(q => q.Joins).Returns([]);
        command.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        command.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        command.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        command.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateReturnsFailureWhenContainerIsNull()
    {
        var command = new Mock<IQueryCommand>();
        command.Setup(q => q.Joins).Returns([]);
        command.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        command.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        command.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        command.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(command.Object, null!, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateSucceedsWhenContainerPathIsIDatabasePath()
    {
        var dbPath = new DatabasePath(string.Empty, "dbo", "customers");
        var idField = new Mock<IField>();
        idField.Setup(f => f.Name).Returns("Id");
        idField.Setup(f => f.IsIdentity).Returns(false);
        idField.Setup(f => f.IsComputed).Returns(false);

        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns([idField.Object]);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([idField.Object]);

        var container = new Mock<IDataContainer>();
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.ReferencingKeys)
            .Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());

        var command = new Mock<IQueryCommand>();
        command.Setup(q => q.Joins).Returns([]);
        command.Setup(q => q.Filter).Returns((IFilterExpression?)null);
        command.Setup(q => q.Projection).Returns((IProjectionExpression?)null);
        command.Setup(q => q.Ordering).Returns((IOrderingExpression?)null);
        command.Setup(q => q.Paging).Returns((IPagingExpression?)null);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue();
    }
}
