using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Collections.Attributes;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.RestEndpoints.Tests.Security;

/// <summary>
/// FDW-9707: the checks every endpoint runs are the options of <see cref="EndpointCheckTypes"/>, each in the order it states. FDW's permission check
/// runs first and its authorization-target check second; a host's own check runs in its order; two checks that state one order, or a check that
/// states none, stop the host.
/// </summary>
[Trait("Category", "Security")]
public sealed class EndpointCheckTypesTests
{
    /// <summary>The pre-processor of the host check: it does nothing, the tests read only where it is attached.</summary>
    public sealed class HostPreProcessor : IGlobalPreProcessor
    {
        public Task PreProcessAsync(IPreProcessorContext context, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>A host's own check, after FDW's two; registered by <see cref="EndpointCheckTypeRegistration"/>.</summary>
    [TypeOption(typeof(EndpointCheckTypes), "HostCheck")]
    public sealed class HostCheck : EndpointCheckTypeBase
    {
        public HostCheck() : base("HostCheck", 300) { }

        public override IGlobalPreProcessor CreatePreProcessor() => new HostPreProcessor();
    }

    /// <summary>A check that states the order FDW's target check states; never registered, handed to the order check directly.</summary>
    public sealed class CollidingCheck : EndpointCheckTypeBase
    {
        public CollidingCheck() : base("CollidingCheck", 200) { }

        public override IGlobalPreProcessor CreatePreProcessor() => new HostPreProcessor();
    }

    /// <summary>A check that states no order; never registered, handed to the order check directly.</summary>
    public sealed class UnorderedCheck : EndpointCheckTypeBase
    {
        public UnorderedCheck() : base("UnorderedCheck", null) { }

        public override IGlobalPreProcessor CreatePreProcessor() => new HostPreProcessor();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ThePermissionCheckRunsFirstAndTheTargetCheckSecond()
    {
        var ordered = EndpointCheckTypes.Ordered(NullLogger<EndpointCheckTypes>.Instance);

        ordered.IsSuccess.ShouldBeTrue();
        ordered.ShouldHaveSucceeded().ShouldNotBeNull().Take(2).Select(check => check.CreatePreProcessor().GetType())
            .ShouldBe([typeof(PermissionClaimsPreProcessor), typeof(AuthorizationTargetPreProcessor)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AHostCheckIsAttachedInItsOrder()
    {
        var ordered = EndpointCheckTypes.Ordered(NullLogger<EndpointCheckTypes>.Instance);

        ordered.IsSuccess.ShouldBeTrue();
        ordered.ShouldHaveSucceeded().ShouldNotBeNull().Select(check => check.CreatePreProcessor().GetType())
            .ShouldBe([typeof(PermissionClaimsPreProcessor), typeof(AuthorizationTargetPreProcessor), typeof(HostPreProcessor)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TwoChecksThatStateOneOrderAreRefused()
    {
        var ordered = EndpointCheckTypes.Ordered(
            [new PermissionClaimsEndpointCheck(), new AuthorizationTargetEndpointCheck(), new CollidingCheck()], NullLogger<EndpointCheckTypes>.Instance);

        ordered.IsFailure.ShouldBeTrue();
        var message = ordered.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("AuthorizationTarget");
        message.ShouldContain("CollidingCheck");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ACheckThatStatesNoOrderIsRefused()
    {
        var ordered = EndpointCheckTypes.Ordered([new PermissionClaimsEndpointCheck(), new UnorderedCheck()], NullLogger<EndpointCheckTypes>.Instance);

        ordered.IsFailure.ShouldBeTrue();
        ordered.CurrentMessage.ShouldNotBeNull().ShouldContain("UnorderedCheck");
    }
}
