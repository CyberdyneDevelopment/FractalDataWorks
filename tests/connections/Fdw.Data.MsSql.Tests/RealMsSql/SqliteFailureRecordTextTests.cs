using System;
using Fdw.Data.Sqlite.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The text a record keeps of a SQLite statement failure (FDW-11119).</summary>
public sealed class SqliteFailureRecordTextTests
{
    [Fact]
    public void ARecordKeepsTheErrorCodeAndNotTheTextOfTheDatabase()
    {
        var message = SqliteConnectionLog<SqliteFailureRecordTextTests>.StatementFailed(NullLogger<SqliteFailureRecordTextTests>.Instance, new InvalidOperationException("refused"), "Lake", 3091, "cannot store PLUMMARKER");

        FailureRecordText.Of(Failure.From(message)).ShouldBe("SQLite rejected the statement with error 3091 (SQLITE-22007)");
    }
}
