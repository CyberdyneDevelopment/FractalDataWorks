using System.Threading;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Abstractions.Tests;

/// <summary>
/// FDW-10081: a connection answers a cancel whether its caller cancelled or the gateway's time limit passed. The gateway tells the two apart.
/// </summary>
public sealed class QueryTimeLimitTests
{
    private static Result<int> Judge(Result<int> result, bool limitPassed, bool callerCancelled)
    {
        using var limit = new CancellationTokenSource();
        if (limitPassed)
            limit.Cancel();

        return QueryTimeLimit.Judge(result, limit, 30, NullLogger<QueryTimeLimitTests>.Instance, new CancellationToken(callerCancelled));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ACancelTheLimitCausedIsTheTimeout()
    {
        var judged = Judge(Cancelled.From(), limitPassed: true, callerCancelled: false);

        judged.IsFailure.ShouldBeTrue();
        judged.IsCancelled.ShouldBeFalse();
        judged.FailureResultCode().ShouldBe(111000);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheCallersCancelStaysACancelAlsoWhenTheLimitPassedToo(bool limitPassed)
        => Judge(Cancelled.From(), limitPassed, callerCancelled: true).IsCancelled.ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ACancelOfAConnectionWithNoLimitIsReturnedAsItIs()
        => QueryTimeLimit.Judge<int, QueryTimeLimitTests>(Cancelled.From(), null, 0, NullLogger<QueryTimeLimitTests>.Instance, CancellationToken.None).IsCancelled.ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ASuccessThatCameAsTheLimitPassedKeepsItsValue()
    {
        Judge(Result<int>.Succeeded(7), limitPassed: true, callerCancelled: false).HasSucceeded(out var value).ShouldBeTrue();
        value.ShouldBe(7);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AFailureThatCameAsTheLimitPassedKeepsItsOwnMessage()
        => Judge(Failure.From(new GenericMessage("the database refused the key")), limitPassed: true, callerCancelled: false)
            .CurrentMessage.ShouldBe("the database refused the key");
}
