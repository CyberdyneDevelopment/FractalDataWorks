using System;
using Fdw.Results;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.PostgreSql.Tests;

/// <summary>The text a record keeps of a PostgreSQL statement failure (FDW-11119).</summary>
public sealed class PostgreSqlFailureRecordTextTests
{
    [Fact]
    public void ARecordKeepsTheSqlStateAndNotTheTextOfTheServer()
    {
        var message = PostgreSqlConnectionLog<PostgreSqlFailureRecordTextTests>.StatementFailed(NullLogger<PostgreSqlFailureRecordTextTests>.Instance, new InvalidOperationException("refused"), "SELECT 1", "22P02", "invalid input: PLUMMARKER");
        var kept = FailureRecordText.Of(Failure.From(message));

        kept.ShouldContain("22P02");
        kept.ShouldNotContain("PLUMMARKER");
        kept.ShouldNotContain("SELECT 1");
    }
}
