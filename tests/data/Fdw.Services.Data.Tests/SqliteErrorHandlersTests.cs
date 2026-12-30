using System;
using System.Globalization;
using System.Linq;
using Fdw.Data.Sqlite.ErrorHandlers;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Tests;

/// <summary>An error of SQLite has the answer it has on SQL Server and PostgreSQL (FDW-10657, FDW-10661).</summary>
public sealed class SqliteErrorHandlersTests
{
    private const int Constraint = 19;

    private static IGenericMessage MessageOf(Exception exception) => SqliteErrorHandlers.FailureMessage(NullLogger.Instance, exception, "Local");

    private static IResultCategory CategoryOf(string code) =>
        ResultCategories.ById(int.Parse(code[(code.AsSpan().LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture) / 10000);

    [Theory]
    [InlineData(2067, "SQLITE-40001", 409)]
    [InlineData(1555, "SQLITE-40001", 409)]
    [InlineData(2579, "SQLITE-40001", 409)]
    [InlineData(787, "SQLITE-40002", 409)]
    [InlineData(1299, "SQLITE-90000", 500)]
    [InlineData(275, "SQLITE-90001", 500)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ARefusedRowHasItsOwnCodeAndIsNotRetried(int extendedErrorCode, string code, int status)
    {
        MessageOf(new SqliteException("x", Constraint, extendedErrorCode)).Code.ShouldBe(code);
        CategoryOf(code).HttpStatus.ShouldBe(status);
        CategoryOf(code).IsRetryable.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, 1, "SQLITE-22007", 400, false)]
    [InlineData(18, 18, "SQLITE-22007", 400, false)]
    [InlineData(Constraint, 1811, "SQLITE-22007", 400, false)]
    [InlineData(20, 20, "SQLITE-22007", 400, false)]
    [InlineData(5, 5, "SQLITE-81001", 503, true)]
    [InlineData(5, 517, "SQLITE-81001", 503, true)]
    [InlineData(6, 262, "SQLITE-81001", 503, true)]
    [InlineData(8, 8, "SQLITE-69001", 500, false)]
    [InlineData(10, 266, "SQLITE-79751", 502, true)]
    [InlineData(14, 14, "SQLITE-79751", 502, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnotherErrorHasTheCategoryOfItsPrimaryCode(int errorCode, int extendedErrorCode, string code, int status, bool retried)
    {
        MessageOf(new SqliteException("x", errorCode, extendedErrorCode)).Code.ShouldBe(code);
        CategoryOf(code).HttpStatus.ShouldBe(status);
        CategoryOf(code).IsRetryable.ShouldBe(retried);
    }

    [Theory]
    [InlineData(2067, "UNIQUE constraint failed: line.code", "line.code")]
    [InlineData(1299, "NOT NULL constraint failed: line.amount", "line.amount")]
    [InlineData(275, "CHECK constraint failed: ck_line_amount", "ck_line_amount")]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void TheMessageHasTheColumnOrTheConstraint(int extendedErrorCode, string text, string expected)
        => MessageOf(new SqliteException(text, Constraint, extendedErrorCode)).Message.ShouldContain(expected);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnErrorThatIsNotOfTheDatabaseIsAFailedExecution()
        => MessageOf(new InvalidOperationException("x")).Code.ShouldBe("SQLITE-79751");

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void NoTwoHandlersHaveTheSameExtendedErrorCode()
    {
        SqliteErrorHandlers.All().Count.ShouldBe(13);
        SqliteErrorHandlers.All().Select(handler => handler.ExtendedErrorCode).Distinct().Count().ShouldBe(13);
    }
}
