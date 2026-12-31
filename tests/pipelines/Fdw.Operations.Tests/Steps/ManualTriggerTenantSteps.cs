using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Execution;
using Fdw.Results;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of ManualTriggerTenant.feature: the real choice of the tenant a person's manual trigger records, over the server settings held in memory (FDW-8428).</summary>
[Binding]
internal sealed class ManualTriggerTenantSteps
{
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
    private static readonly Guid System = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");
    private static readonly Guid TenantB = Guid.Parse("0b000000-0000-0000-0000-00000000000b");

    private static readonly Dictionary<string, Guid> Tenants = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        ["global"] = Global,
        ["tenant B"] = TenantB,
        ["system"] = System,
    };

    private readonly ExecutionItemReachScenario _scenario;
    private IRunTenantChoice? _choice;
    private Guid? _stated;

    public ManualTriggerTenantSteps(ExecutionItemReachScenario scenario) => _scenario = scenario;

    [Given("the host declares {string} as {string}")]
    public void GivenTheHostDeclaresAs(string setting, string value) => _scenario.Reach.Declared[setting] = value;

    [When("the current choice of the trigger's tenant is asked")]
    public async Task WhenTheCurrentChoiceIsAsked()
    {
        var current = await Trigger().Current(TestContext.Current.CancellationToken);
        _scenario.Last = current.WithoutValue();
        _choice = current.HasSucceeded(out var currentValue) ? currentValue : null;
    }

    [When("the trigger's tenant is worked out for a caller in {string} and a pipeline of {string}")]
    public async Task WhenTheTenantIsWorkedOut(string caller, string pipeline)
    {
        await WhenTheCurrentChoiceIsAsked();
        _stated = _choice!.TenantOf(Tenants[caller], Tenants[pipeline]);
    }

    [When("the trigger's tenant is worked out for a caller in {string} and a pipeline of no tenant")]
    public async Task WhenTheTenantIsWorkedOutForAPipelineOfNoTenant(string caller)
    {
        await WhenTheCurrentChoiceIsAsked();
        _stated = _choice!.TenantOf(Tenants[caller], null);
    }

    [Then("the choice is {string}")]
    public void ThenTheChoiceIs(string name)
    {
        _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_scenario.Last.ShouldNotBeNull().CurrentMessage);
        _choice.ShouldNotBeNull().Name.ShouldBe(name);
    }

    [Then("the refusal names the choices {string}")]
    public void ThenTheRefusalNamesTheChoices(string choices)
        => _scenario.Last.ShouldNotBeNull().Messages.Select(m => m.Message).ShouldContain(message => message.Contains(choices, StringComparison.Ordinal));

    [Then("the trigger states the tenant {string}")]
    public void ThenTheTriggerStatesTheTenant(string tenant) => _stated.ShouldBe(Tenants[tenant]);

    [Then("the trigger states no tenant")]
    public void ThenTheTriggerStatesNoTenant() => _stated.ShouldBeNull();

    [Then("the choice needs the pipeline's tenant {word}")]
    public void ThenTheChoiceNeedsThePipelinesTenant(string needs) => _choice.ShouldNotBeNull().NeedsPipelinesTenant.ShouldBe(bool.Parse(needs));

    [Then("the root item is recorded in the tenant {string}")]
    public void ThenTheRootItemIsRecordedIn(string tenant)
    {
        _scenario.Last.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_scenario.Last.ShouldNotBeNull().CurrentMessage);
        _scenario.Store.Items.Single().TenantId.ShouldBe(Tenants[tenant]);
    }

    [Then("the refusal tells the caller {string}")]
    public void ThenTheRefusalTellsTheCaller(string text)
        => _scenario.Last.ShouldNotBeNull().Messages[0].ShouldBeAssignableTo<IClientMessage>().ShouldNotBeNull().ClientText.ShouldBe(text);

    private ManualTriggerTenants Trigger() => _scenario.Reach.ManualTrigger(new ExecutionItemReachAccessor(null));
}
