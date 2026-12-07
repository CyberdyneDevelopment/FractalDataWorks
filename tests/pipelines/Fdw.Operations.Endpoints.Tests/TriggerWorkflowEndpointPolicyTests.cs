using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Endpoints.Executions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests;

/// <summary>
/// FDW-9167: the route that starts a workflow asks a permission some role or grant supplies. It asked <c>workflows:execute</c>, which the seeded catalogue does not hold
/// (it holds <c>workflows:read</c>, <c>:write</c>, <c>:delete</c> and <c>:delegate</c>), so the route refused every caller. It asks <c>pipelines:execute</c>, as every other route that starts a run does.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Authorization")]
public sealed class TriggerWorkflowEndpointPolicyTests
{
    private sealed class Probe(ILogger<TriggerWorkflowEndpointBase> logger, IExecutionTracker tracker) : TriggerWorkflowEndpointBase(logger, tracker)
    {
        internal string Asked => ExecutePolicy;
    }

    [Fact]
    public void TheWorkflowTriggerRouteAsksPipelinesExecuteLikeTheOtherRoutesThatStartARun()
    {
        var route = new Probe(NullLogger<TriggerWorkflowEndpointBase>.Instance, new Mock<IExecutionTracker>().Object);

        route.Asked.ShouldBe("pipelines:execute");
    }
}
