using System;
using Fdw.Data.Abstractions;
using Fdw.Data.PostgreSql;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sql;
using Shouldly;
using Xunit;

namespace Fdw.Data.PostgreSql.Tests;

public sealed class PlPgSqlDialectTests
{
    private readonly PlPgSqlDialect _sut = PlPgSqlDialect.Instance;

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void AKeyListIsOneJsonParameterReadTypedByTheFilteredTable()
    {
        var form = ((IKeyListSpillDialect)_sut).KeyListSpill("abc123", "\"public\".\"orders\"", "id", "@kl0");

        form.Before.ShouldBeEmpty();
        form.After.ShouldBeEmpty();
        form.Subquery.ShouldBe("SELECT k.\"id\" FROM json_populate_recordset(null::\"public\".\"orders\", @kl0::json) AS k");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void AKeyListTravelsAsAJsonArrayOfObjectsKeyedByTheColumn()
    {
        ((IKeyListSpillDialect)_sut).KeyListJson("id", [1, 2]).ShouldBe("[{\"id\":1},{\"id\":2}]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void QuoteIdentifierWrapsInDoubleQuotes()
    {
        _sut.QuoteIdentifier("Col").ShouldBe("\"Col\"");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void QuoteIdentifierPreservesCase()
    {
        _sut.QuoteIdentifier("MyTable").ShouldBe("\"MyTable\"");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void ParameterPrefixIsAtSign()
    {
        _sut.ParameterPrefix.ShouldBe("@");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void AlwaysFalsePredicateIsFALSE()
    {
        _sut.AlwaysFalsePredicate.ShouldBe("FALSE");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void BuildPagingClauseEmitsLimitOffset()
    {
        var paging = new PagingExpression { Skip = 10, Take = 5 };
        _sut.BuildPagingClause(paging).ShouldBe("LIMIT 5 OFFSET 10");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void BuildPagingClauseWithZeroSkipEmitsLimitZeroOffset()
    {
        var paging = new PagingExpression { Skip = 0, Take = 20 };
        _sut.BuildPagingClause(paging).ShouldBe("LIMIT 20 OFFSET 0");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void BuildPagingClauseThrowsWhenSkipIsNegative()
    {
        var paging = new PagingExpression { Skip = -1, Take = 10 };
        Should.Throw<ArgumentException>(() => _sut.BuildPagingClause(paging));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void BuildPagingClauseThrowsWhenTakeIsZero()
    {
        var paging = new PagingExpression { Skip = 0, Take = 0 };
        Should.Throw<ArgumentException>(() => _sut.BuildPagingClause(paging));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void BuildPagingClauseThrowsWhenTakeIsNegative()
    {
        var paging = new PagingExpression { Skip = 0, Take = -5 };
        Should.Throw<ArgumentException>(() => _sut.BuildPagingClause(paging));
    }

    [Theory]
    [InlineData(true, "TRUE")]
    [InlineData(false, "FALSE")]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void ABooleanIsWrittenAsTrueOrFalse(bool value, string literal)
    {
        _sut.BooleanLiteral(value).ShouldBe(literal);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void InstanceIsSingleton()
    {
        PlPgSqlDialect.Instance.ShouldBeSameAs(PlPgSqlDialect.Instance);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void NameIsPlPgSql()
    {
        _sut.Name.ShouldBe("PlPgSql");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public void SupportsSchemaNamespaceIsTrue()
    {
        _sut.SupportsSchemaNamespace.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void TheLikeEscapeCharacterIsAnExclamationMark()
    {
        _sut.LikeEscapeCharacter.ShouldBe('!');
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void PostgreSqlReadsPercentAndUnderscoreAsPatternSyntaxAndNotTheBracket()
    {
        // PostgreSQL's LIKE has no character sets, so a bracket in the caller's text is only text.
        _sut.LikeMetaCharacters.ShouldBe("%_");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void PostgreSqlMatchesPatternsIgnoringCaseWithIlike()
    {
        // PostgreSQL's LIKE is case-sensitive; the filter operators' in-memory Matches ignores case, so the
        // dialect names the operator that does, and Contains means one thing on every connection kind.
        _sut.PatternMatchOperator.ShouldBe("ILIKE");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void QuoteIdentifierDoublesADoubleQuote()
    {
        _sut.QuoteIdentifier("a\"b").ShouldBe("\"a\"\"b\"");
    }
}
