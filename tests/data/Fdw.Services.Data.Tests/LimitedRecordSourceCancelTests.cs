using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Limits;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-10081: a record source whose connection returns the cancel as a record, instead of throwing it, ends in the timeout when the time limit stopped it
/// and in a cancel when the caller did.
/// </summary>
public sealed class LimitedRecordSourceCancelTests
{
    private static async Task<List<Result<DataRecord>>> Read(bool limitPassed, CancellationToken callersToken)
    {
        var limit = new CancellationTokenSource();
        if (limitPassed)
            await limit.CancelAsync();

        await using var source = new LimitedRecordSource(
            new StatedRecords(Cancelled.From()), new ConnectionLimitLease(new List<ConnectionLimitConfiguration>()), limit, 30, NullLogger<DataGatewayService>.Instance);
        var records = new List<Result<DataRecord>>();
        await foreach (var record in source.Read(callersToken))
        {
            records.Add(record);
        }

        return records;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACancelledRecordAfterTheLimitPassedIsTheTimeout()
    {
        var last = (await Read(limitPassed: true, TestContext.Current.CancellationToken)).ShouldHaveSingleItem();

        last.IsFailure.ShouldBeTrue();
        last.FailureResultCode().ShouldBe(111000);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACancelledRecordOfTheCallersCancelStaysACancel()
        => (await Read(limitPassed: true, new CancellationToken(canceled: true))).ShouldHaveSingleItem().IsCancelled.ShouldBeTrue();
}
