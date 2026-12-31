using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// A query that claims its rows (FDW-9487) is read under an update lock that its unit holds until it ends, row locks only, found by an index
/// seek on its key and never on a flag column (FDW-10108); a claim that also pages is refused before anything is built, and a query that claims nothing takes no hint.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlQueryClaimTests
{
    private readonly MsSqlQueryTranslator _sut = new();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AClaimIsReadUnderAnUpdateLockByAnIndexSeek()
    {
        var translated = await _sut.Translate(Query(claims: true), Container().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.ShouldHaveSucceeded().CommandText.ShouldContain(" WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE ");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AClaimLeavesOnlyItsKeyOpenToTheSeek()
    {
        var translated = await _sut.Translate(Query(claims: true, CurrentMember()), Container().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.HasSucceeded(out var sql).ShouldBeTrue(translated.CurrentMessage);
        sql!.CommandText.ShouldEndWith(
            " WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE [Id] = @p0 AND CASE WHEN [IsCurrent] = 1 AND [IsDeleted] = 0 THEN 1 ELSE 0 END = 1");
        sql.Parameters["@p0"].Value.ShouldBe(5);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AClaimOfFlagsInsideAGroupLeavesNoneOfThemOpenToTheSeek()
    {
        var nested = new FilterExpression { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [CurrentMember().Root!, Equal("IsEnabled", true)] } };

        var translated = await _sut.Translate(Query(claims: true, nested), Container().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.HasSucceeded(out var sql).ShouldBeTrue(translated.CurrentMessage);
        sql!.CommandText.ShouldEndWith(
            " WHERE [Id] = @p0 AND CASE WHEN [IsCurrent] = 1 AND [IsDeleted] = 0 AND [IsEnabled] = 1 THEN 1 ELSE 0 END = 1");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AReadThatClaimsNothingKeepsItsFlagConditionsForAFilteredIndex()
    {
        var translated = await _sut.Translate(Query(claims: false, CurrentMember()), Container().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.HasSucceeded(out var sql).ShouldBeTrue(translated.CurrentMessage);
        sql!.CommandText.ShouldEndWith(" WHERE ([Id] = @p0 AND [IsCurrent] = 1 AND [IsDeleted] = 0)");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AQueryThatClaimsNothingTakesNoHint()
    {
        var translated = await _sut.Translate(Query(claims: false), Container().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.ShouldHaveSucceeded().CommandText.ShouldNotContain("UPDLOCK");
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

        var translated = await _sut.Translate(paged, Container().Object, NullLogger<MsSqlQueryTranslator>.Instance, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62041");
    }

    private static QueryCommand<Dictionary<string, object?>> Query(bool claims) => Query(claims, IdIs(5));

    private static QueryCommand<Dictionary<string, object?>> Query(bool claims, FilterExpression filter)
        => new() { Filter = filter, ClaimsRows = claims };

    private static FilterExpression IdIs(int id) => new() { Root = Equal("Id", id) };

    // The filter a configuration write claims its member with: the Id of its current row that is not deleted.
    private static FilterExpression CurrentMember()
        => new() { Root = new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("Id", 5), Equal("IsCurrent", true), Equal("IsDeleted", false)] } };

    private static FilterCondition Equal(string column, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = value };

    private static Mock<IDataContainer> Container()
    {
        var idField = new Mock<IField>();
        idField.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        idField.Setup(f => f.Name).Returns("Id");
        IField[] fields = [idField.Object];
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns("DataSet");
        container.As<IStorageContainer>().Setup(c => c.Name).Returns("DataSet");
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(new DatabasePath(string.Empty, "data", "DataSet"));
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.ReferencingKeys).Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded([]));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        return container;
    }
}
