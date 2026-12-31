using Fdw.Orchestration.Abstractions;
using Fdw.Orchestration.Caching;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Orchestration.Pipelines.Tests;

/// <summary>
/// FDW-9359: the key a cacheable step's result is stored under states the tenant the execution runs in, the orchestration and step ids and a hash of the input's content. The
/// old key carried no tenant and the reference hash of the input dictionary, so a second tenant's step of the same id could be given the first tenant's cached result.
/// </summary>
public sealed class OrchestrationStepCacheKeyTests
{
    private static readonly Guid TenantA = Guid.Parse("93590000-0000-0000-0000-00000000000a");
    private static readonly Guid TenantB = Guid.Parse("93590000-0000-0000-0000-00000000000b");

    private static IOrchestrationContext ContextOf(Guid? tenant, string orchestrationId = "nightly-load", bool accessorRegistered = true)
    {
        var services = new Mock<IServiceProvider>();
        if (accessorRegistered)
        {
            var identity = new Mock<IAuthenticationContext>();
            identity.SetupGet(i => i.ActiveTenantId).Returns(tenant);
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupGet(a => a.Current).Returns(tenant is null ? null : identity.Object);
            services.Setup(s => s.GetService(typeof(IAuthenticationContextAccessor))).Returns(accessor.Object);
        }

        var orchestration = new Mock<IOrchestration>();
        orchestration.SetupGet(o => o.OrchestrationId).Returns(orchestrationId);

        var context = new Mock<IOrchestrationContext>();
        context.SetupGet(c => c.ExecutionId).Returns(Guid.NewGuid());
        context.SetupGet(c => c.Services).Returns(services.Object);
        context.SetupGet(c => c.Orchestration).Returns(orchestration.Object);
        return context.Object;
    }

    private static Result<string> Key(IOrchestrationContext context, IReadOnlyDictionary<string, object?> input, string stepId = "load-customers")
        => OrchestrationStepCacheKey.Build(context, stepId, input, NullLogger<OrchestrationStepCacheKeyTests>.Instance);

    private static Dictionary<string, object?> Input(params (string Name, object? Value)[] values)
        => values.ToDictionary(v => v.Name, v => v.Value);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TwoTenantsRunningOneStepIdOnEqualInputAreGivenTwoKeys()
    {
        var input = Input(("region", "emea"), ("limit", 10));

        var first = Key(ContextOf(TenantA), input);
        var second = Key(ContextOf(TenantB), input);

        first.IsSuccess.ShouldBeTrue(first.CurrentMessage);
        second.IsSuccess.ShouldBeTrue(second.CurrentMessage);
        var firstKey = first.ShouldHaveSucceeded().ShouldNotBeNull();
        var secondKey = second.ShouldHaveSucceeded().ShouldNotBeNull();
        firstKey.ShouldNotBe(secondKey);
        firstKey.ShouldContain(TenantA.ToString("N"));
        secondKey.ShouldContain(TenantB.ToString("N"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void TheSameInputInOneInstanceNeverStandsForTwoTenantsInOneKey()
    {
        // The old key hashed the dictionary object, so one shared instance gave every tenant the same key.
        var shared = Input(("region", "emea"));

        Key(ContextOf(TenantA), shared).ShouldHaveSucceeded().ShouldNotBe(Key(ContextOf(TenantB), shared).ShouldHaveSucceeded());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void EqualContentInTwoObjectsAndAnyOrderIsOneKey()
    {
        var first = Key(ContextOf(TenantA), Input(("region", "emea"), ("limit", 10)));
        var second = Key(ContextOf(TenantA), Input(("limit", 10), ("region", "emea")));

        first.IsSuccess.ShouldBeTrue(first.CurrentMessage);
        first.ShouldHaveSucceeded().ShouldBe(second.ShouldHaveSucceeded());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void DifferentContentIsADifferentKey()
    {
        var first = Key(ContextOf(TenantA), Input(("region", "emea")));
        var second = Key(ContextOf(TenantA), Input(("region", "apac")));

        first.ShouldHaveSucceeded().ShouldNotBe(second.ShouldHaveSucceeded());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TwoOrchestrationsRunningOneStepIdAreGivenTwoKeys()
    {
        var input = Input(("region", "emea"));

        Key(ContextOf(TenantA, "nightly-load"), input).ShouldHaveSucceeded().ShouldNotBe(Key(ContextOf(TenantA, "weekly-load"), input).ShouldHaveSucceeded());
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TwoStepsOfOneOrchestrationAreGivenTwoKeys()
    {
        var input = Input(("region", "emea"));
        var context = ContextOf(TenantA);

        Key(context, input, "load-customers").ShouldHaveSucceeded().ShouldNotBe(Key(context, input, "load-orders").ShouldHaveSucceeded());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AnExecutionWithNoActiveTenantIsGivenNoKey()
    {
        var result = Key(ContextOf(null), Input(("region", "emea")));

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void AnExecutionWithNoAuthenticationContextRegisteredIsGivenNoKey()
    {
        var result = Key(ContextOf(TenantA, accessorRegistered: false), Input(("region", "emea")));

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AnInputValueWithNoJsonFormIsGivenNoKey()
    {
        var result = Key(ContextOf(TenantA), Input(("type", typeof(string))));

        result.IsFailure.ShouldBeTrue();
    }
}
