using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>FDW-7025: a record stream cancelled before its first record is written is answered as the cancel (HTTP 499), not as a failure and not as an empty 200.</summary>
public sealed class StreamRecordsCancelTests
{
    private sealed class StreamRequest
    {
    }

    private sealed class StreamProbe(Func<Result<IRecordSource<DataRecord>>> open)
        : StreamRecordsEndpointBase<StreamRequest>(new ResponseStreamingOptions(10, 1), NullLogger<StreamRecordsEndpointBase<StreamRequest>>.Instance)
    {
        protected override string ResourceName => "probe";

        protected override string Route => "/probe/export";

        protected override string PolicyName => "probe:export";

        protected override IReadOnlyDictionary<string, object> FormatChoices(StreamRequest request) => new Dictionary<string, object>(StringComparer.Ordinal);

        protected override Task<Result<IRecordSource<DataRecord>>> OpenRecords(StreamRequest request, CancellationToken cancellationToken) => Task.FromResult(open());
    }

    private static async Task<int> Answered(Func<Result<IRecordSource<DataRecord>>> open)
    {
        var endpoint = Factory.Create<StreamProbe>(
            (DefaultHttpContext context) =>
            {
                context.AddTestServices(services => services.AddLogging());
                context.Request.Headers.Accept = NothingWrittenFormat.AcceptedMediaType;
            },
            open);

        await endpoint.HandleAsync(new StreamRequest(), TestContext.Current.CancellationToken);
        return endpoint.HttpContext.Response.StatusCode;
    }

    [Fact]
    public async Task ACancelledOpenOfTheRecordsIsAnswered499() =>
        (await Answered(() => Cancels.Of<IRecordSource<DataRecord>>())).ShouldBe(CancelledResult.HttpStatus);

    [Fact]
    public async Task ACancelledReadOfTheFirstRecordIsAnswered499AndTheSourceIsDisposed()
    {
        await using var source = new FirstRecordCancelledSource();

        (await Answered(() => Result<IRecordSource<DataRecord>>.Succeeded(source))).ShouldBe(CancelledResult.HttpStatus);
        source.Disposed.ShouldBeTrue();
    }
}
