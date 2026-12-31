using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.PostgreSql.Tests.Translators;

/// <summary>
/// A query that claims its rows (FDW-9487) locks them until its transaction ends (<c>FOR UPDATE</c>); a claim that also pages is refused
/// before anything is built, and a query that claims nothing locks nothing.
/// </summary>
[Collection(nameof(PostgreSqlTestCollection))]
public sealed class PostgreSqlQueryClaimTests
{
    private readonly PostgreSqlQueryTranslator _sut = new();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AClaimLocksItsRowsForUpdate()
    {
        var translated = await _sut.Translate(Query(claims: true), Container().Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.ShouldHaveSucceeded().CommandText.ShouldEndWith(" FOR UPDATE");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AQueryThatClaimsNothingLocksNothing()
    {
        var translated = await _sut.Translate(Query(claims: false), Container().Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.ShouldHaveSucceeded().CommandText.ShouldNotContain("FOR UPDATE");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AClaimThatPagesIsRefused()
    {
        var paged = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = IdIs(5),
            Paging = new PagingExpression { Skip = 0, Take = 1 },
            ClaimsRows = true,
        };

        var translated = await _sut.Translate(paged, Container().Object, NullLogger<PostgreSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62041");
    }

    private static QueryCommand<Dictionary<string, object?>> Query(bool claims)
        => new() { Filter = IdIs(5), ClaimsRows = claims };

    private static FilterExpression IdIs(int id)
        => new() { Root = new FilterCondition { PropertyName = "id", Operator = FilterOperators.ByName("Equal"), Value = id } };

    private static Mock<IDataContainer> Container()
    {
        var idField = new Mock<IField>();
        idField.Setup(f => f.Name).Returns("id");
        IField[] fields = [idField.Object];
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns("data_set");
        container.As<IStorageContainer>().Setup(c => c.Name).Returns("data_set");
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(new PostgreSqlDatabasePath(string.Empty, "data", "data_set"));
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.ReferencingKeys).Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        return container;
    }
}
