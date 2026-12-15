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
/// seek; a claim that also pages is refused before anything is built, and a query that claims nothing takes no hint.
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
        var translated = await _sut.Translate(Query(claims: true), Container().Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.Value!.CommandText.ShouldContain(" WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE ");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public async Task AQueryThatClaimsNothingTakesNoHint()
    {
        var translated = await _sut.Translate(Query(claims: false), Container().Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        translated.IsSuccess.ShouldBeTrue(translated.CurrentMessage);
        translated.Value!.CommandText.ShouldNotContain("UPDLOCK");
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

        var translated = await _sut.Translate(paged, Container().Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        translated.IsFailure.ShouldBeTrue();
        translated.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62041");
    }

    private static QueryCommand<Dictionary<string, object?>> Query(bool claims)
        => new() { Filter = IdIs(5), ClaimsRows = claims };

    private static FilterExpression IdIs(int id)
        => new() { Root = new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = id } };

    private static Mock<IDataContainer> Container()
    {
        var idField = new Mock<IField>();
        idField.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        idField.Setup(f => f.Name).Returns("Id");
        IField[] fields = [idField.Object];
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>())).Returns(fields);

        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns("DataSet");
        container.As<IStorageContainer>().Setup(c => c.Name).Returns("DataSet");
        container.As<IStorageContainer>().Setup(c => c.Path).Returns(new DatabasePath(string.Empty, "data", "DataSet"));
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.ReferencingKeys).Returns(GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success([]));
        container.Setup(c => c.Keys).Returns(new List<IContainerKey>());
        return container;
    }
}
