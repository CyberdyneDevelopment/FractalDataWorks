using System;
using System.Globalization;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.PostgreSql.ErrorHandlers;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.Tests;

/// <summary>A row PostgreSQL refuses has the answer it has on SQL Server, and never the retryable 502 of a failed service (FDW-10612).</summary>
public sealed class PostgreSqlErrorHandlersTests
{
    private static readonly IGenericMessage General = GenericMessage.Create(MessageSeverity.Error, "the caller's own", "PGSQL-71001", "test");

    private static IGenericMessage MessageOf(Exception exception) =>
        PostgreSqlErrorHandlers.FailureMessage(NullLogger.Instance, exception, "INSERT INTO t", () => General);

    private static PostgresException Error(string sqlState, string text) => new(text, "FEHLER", "ERROR", sqlState);

    [Theory]
    [InlineData("23505", "PGSQL-40001", 409)]
    [InlineData("23503", "PGSQL-40002", 409)]
    [InlineData("23502", "PGSQL-90000", 500)]
    [InlineData("23514", "PGSQL-90001", 500)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ARefusedRowHasItsOwnCodeAndIsNotRetried(string sqlState, string code, int status)
    {
        var message = MessageOf(Error(sqlState, "a text in any language"));

        message.Code.ShouldBe(code);
        var category = ResultCategories.ById(int.Parse(code[(code.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture) / 10000);
        category.HttpStatus.ShouldBe(status);
        category.IsRetryable.ShouldBeFalse();
    }

    [Theory]
    [InlineData("23502", "null value in column \"amount\" of relation \"line\" violates not-null constraint", "amount")]
    [InlineData("23514", "new row for relation \"line\" violates check constraint \"ck_line_amount\"", "ck_line_amount")]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void TheMessageHasTheColumnOrTheConstraint(string sqlState, string text, string expected)
        => MessageOf(Error(sqlState, text)).Message.ShouldContain(expected);

    [Theory]
    [InlineData("42P01")]
    [InlineData("42601")]
    [InlineData("57P01")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnotherErrorOfTheServerKeepsTheCallersMessage(string sqlState)
        => MessageOf(Error(sqlState, "x")).ShouldBeSameAs(General);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AServerThatCannotBeReachedKeepsTheCallersMessage()
    {
        MessageOf(new NpgsqlException("connection refused")).ShouldBeSameAs(General);
        MessageOf(new TimeoutException("too late")).ShouldBeSameAs(General);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void NoTwoHandlersHaveTheSameSqlState()
        => PostgreSqlErrorHandlers.All().Select(handler => handler.SqlState).Distinct(StringComparer.Ordinal).Count()
            .ShouldBe(PostgreSqlErrorHandlers.All().Count);
}
