using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Protocols.Tds;
using Fdw.Results;
using Fdw.Tds.Endpoints.Hosting;
using Fdw.Tds.Endpoints.Sql;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Tds.Endpoints.Tests;

/// <summary>
/// FDW-6830: a request ends with its DONE on a success and its ERROR on a failure. A cancelled request is neither: it ends with the DONE
/// that acknowledges the client's attention, and no error 50000.
/// </summary>
public sealed class TdsRequestEndTests
{
    [Fact]
    public async Task ACancelledRequestEndsWithTheAttentionAcknowledgementAndNoError()
    {
        var (tokens, context) = await Ended(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());

        tokens.MessageNumbers.ShouldBeEmpty();
        var done = tokens.Dones.ShouldHaveSingleItem();
        done.Token.ShouldBe(TdsTokenTypes.Done);
        done.Status.ShouldBe(TdsDoneStatus.Attention);
        context.AttentionAcknowledged.ShouldBeTrue();
    }

    [Fact]
    public async Task AFailedRequestEndsWithItsErrorAndNoAcknowledgement()
    {
        var (tokens, context) = await Ended(Failure.From(new Fdw.Messages.GenericMessage("the store is unreachable")));

        tokens.MessageNumbers.ShouldHaveSingleItem().ShouldBe(50000);
        (tokens.Dones.ShouldHaveSingleItem().Status & TdsDoneStatus.Error).ShouldBe(TdsDoneStatus.Error);
        context.AttentionAcknowledged.ShouldBeFalse();
    }

    private static async Task<(ResponseTokens Tokens, SqlExecutionContext Context)> Ended(Result outcome)
    {
        var harness = new SqlBatchHarness();
        using var stream = new MemoryStream();
        var response = new TdsResponse(new TdsMessageWriter(stream, NullLogger<TdsMessageWriter>.Instance), 64 * 1024, CancellationToken.None);
        var context = new SqlExecutionContext(harness.Session, harness.Identity, harness.Endpoint, response, NullLogger<TdsListener>.Instance);

        TdsRequestEnd.End(context, outcome, TdsTokenTypes.DoneProcedure);
        (await response.Complete(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        stream.Position = 0;
        var message = await new TdsMessageReader(stream, 10_000_000, NullLogger<TdsMessageReader>.Instance).Read(TestContext.Current.CancellationToken);
        return (ResponseTokens.Read(message.ShouldHaveSucceeded()!.Payload), context);
    }
}
