using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Results;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>
/// A consequence that cannot act writes its line where it fails (FDW-8848): the line carries the code of the failure, so what the evaluator
/// reports as a failed consequence is also in the journal under its own code. Before, the failure was made with no logger and left nothing.
/// </summary>
public sealed class EscalationFailureLogTests
{
    private static EscalationFiring Firing(Guid? runId, string? policy = null) =>
        new(
            new EvaluationSubject("Pipeline", "Orders", Guid.NewGuid(), Guid.NewGuid(), runId),
            "Runs",
            1,
            new EvaluationRule(new Mock<IFilterNode>().Object, "StopRun", policy, []),
            new Dictionary<string, object?>(),
            "consecutiveFailures >= 3");

    private static bool Wrote(CapturingLogger logger, string codeName) =>
        logger.Entries.Exists(entry => string.Equals(entry.Event.Name, OperationsResultCodes.ByName(codeName).Code, StringComparison.Ordinal));

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AConsequenceThatActsOnARunAndGetsNoneFailsAndTheFailureIsLogged()
    {
        var logger = new CapturingLogger();

        var handled = await ResultPolicies.ByName("StopRun").Handle(Firing(runId: null), new Mock<IServiceProvider>().Object, logger, TestContext.Current.CancellationToken);

        handled.IsFailure.ShouldBeTrue();
        Wrote(logger, "EvaluationRunMissing").ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AConsequenceWhoseServiceTheHostDidNotRegisterFailsAndTheFailureIsLogged()
    {
        var logger = new CapturingLogger();

        var handled = await ResultPolicies.ByName("StopRun").Handle(Firing(runId: Guid.NewGuid()), new Mock<IServiceProvider>().Object, logger, TestContext.Current.CancellationToken);

        handled.IsFailure.ShouldBeTrue();
        Wrote(logger, "EvaluationServiceMissing").ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Logging")]
    public async Task AnAlertWhoseRuleNamesNoPolicyFailsAndTheFailureIsLogged()
    {
        var logger = new CapturingLogger();

        var handled = await ResultPolicies.ByName("Alert").Handle(Firing(runId: null, policy: null), new Mock<IServiceProvider>().Object, logger, TestContext.Current.CancellationToken);

        handled.IsFailure.ShouldBeTrue();
        Wrote(logger, "EvaluationPolicyMissing").ShouldBeTrue();
    }
}
