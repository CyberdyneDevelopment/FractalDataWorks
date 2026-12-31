using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Execution;
using Fdw.Operations.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Tests.Execution;

/// <summary>The start check of the settings that widen what callers reach (FDW-9110).</summary>
public sealed class ExecutionReachStartTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations")]
    public async Task TheSettingsAreReportedWithTheStartToken()
    {
        using var start = new CancellationTokenSource();
        var scopes = new Mock<IExecutionTenantScopes>(MockBehavior.Strict);
        scopes.Setup(reach => reach.ReportWidenedReach(start.Token)).ReturnsAsync(Result.Succeeded());

        await new ExecutionReachStart(scopes.Object).StartingAsync(start.Token);

        scopes.Verify(reach => reach.ReportWidenedReach(start.Token), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations")]
    public async Task ASettingTheHostCannotHonorStopsTheStartWithItsMessage()
    {
        var refusal = OperationsLog<ExecutionTenantScopes>.ExecutionReachMembershipsNotRegistered(NullLogger<ExecutionTenantScopes>.Instance, "GlobalWorkloadReachesEveryTenant");
        var scopes = new Mock<IExecutionTenantScopes>(MockBehavior.Strict);
        scopes.Setup(reach => reach.ReportWidenedReach(It.IsAny<CancellationToken>())).ReturnsAsync((Result)Failure.From(refusal));

        var refused = await Should.ThrowAsync<OperationsStartRefusedException>(() => new ExecutionReachStart(scopes.Object).StartingAsync(TestContext.Current.CancellationToken));

        refused.Messages.ShouldContain(message => string.Equals(message.Code, refusal.Code, StringComparison.Ordinal));
        refused.Message.ShouldContain("GlobalWorkloadReachesEveryTenant");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Operations")]
    public async Task ACancelledStartEndsAsACancel()
    {
        using var start = new CancellationTokenSource();
        await start.CancelAsync();
        var scopes = new Mock<IExecutionTenantScopes>(MockBehavior.Strict);
        scopes.Setup(reach => reach.ReportWidenedReach(start.Token)).ReturnsAsync((Result)Cancelled.From());

        await Should.ThrowAsync<OperationCanceledException>(() => new ExecutionReachStart(scopes.Object).StartingAsync(start.Token));
    }
}
