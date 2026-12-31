using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Resiliency.Abstractions;
using NSubstitute;
using Shouldly;
using Xunit;

namespace Fdw.Services.Resiliency.Tests;

/// <summary>
/// FDW-6830: a policy that cannot be read is PolicyNotFound; a policy read that was cancelled is not, and the stage's result is the cancel.
/// </summary>
public sealed class ResiliencyExecutorPolicyReadCancelTests
{
    [Fact]
    public async Task ACancelledPolicyReadPassesUpAsCancelledAndRunsNoStage()
    {
        var policies = Substitute.For<IResiliencyPolicyProvider>();
        policies.Get(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IGenericConfiguration>()));
        var context = Substitute.For<IResiliencyExecutionContext>();
        var ran = false;

        var result = await new ResiliencyExecutor(policies).Execute(
            Guid.NewGuid(),
            _ =>
            {
                ran = true;
                return Task.FromResult(Result.Succeeded());
            },
            context,
            TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
        ran.ShouldBeFalse();
    }
}
