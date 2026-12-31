using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Commands.Data.Abstractions.Tests;

/// <summary>
/// What a connection kind does with a query that claims its rows (FDW-9487): a kind that cannot hold rows refuses it, and a kind that can
/// refuses a claim that joins, stacks, groups or pages. A query that claims nothing passes both.
/// </summary>
public sealed class QueryClaimsTests
{
    private static IQueryCommand Query(bool claims, bool paged = false)
    {
        var query = new Mock<IQueryCommand>();
        query.Setup(q => q.ClaimsRows).Returns(claims);
        query.Setup(q => q.Joins).Returns([]);
        query.Setup(q => q.Unions).Returns([]);
        query.Setup(q => q.Paging).Returns(paged ? Mock.Of<IPagingExpression>() : null);
        return query.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public void AKindThatCannotHoldRowsRefusesAClaim()
    {
        var refused = QueryClaims.Refused(Query(claims: true), "DataSet", "SQLite", NullLogger<QueryClaimsTests>.Instance);

        refused.IsFailure.ShouldBeTrue();
        refused.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62040");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public void AQueryThatClaimsNothingPassesAKindThatCannotHoldRows()
        => QueryClaims.Refused(Query(claims: false), "DataSet", "SQLite", NullLogger<QueryClaimsTests>.Instance).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public void AClaimSentOutsideAUnitOfWorkIsRefusedAndAQueryThatClaimsNothingPasses(bool claims, bool passes)
    {
        var outside = QueryClaims.OutsideUnit(Query(claims), "DataSet", NullLogger<QueryClaimsTests>.Instance);

        outside.IsSuccess.ShouldBe(passes);
        if (!passes) outside.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62042");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public void AClaimThatPagesIsRefusedByAKindThatHonoursClaims()
    {
        var refused = QueryClaims.OneContainer(Query(claims: true, paged: true), "DataSet", "SQL Server", NullLogger<QueryClaimsTests>.Instance);

        refused.IsFailure.ShouldBeTrue();
        refused.Messages.Select(message => message.Code).ShouldContain("DATAABSTRACTIONS-62041");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Concurrency")]
    public void AClaimOfOneContainerByAFilterAndAQueryThatClaimsNothingPassAKindThatHonoursClaims(bool claims)
        => QueryClaims.OneContainer(Query(claims), "DataSet", "SQL Server", NullLogger<QueryClaimsTests>.Instance).IsSuccess.ShouldBeTrue();
}
