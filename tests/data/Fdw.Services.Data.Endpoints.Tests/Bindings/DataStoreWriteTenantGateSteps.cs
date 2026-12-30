using System;
using System.Globalization;
using System.Threading.Tasks;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the writes of a data store behind its tenant gate (FDW-5598).</summary>
[Binding]
public sealed class DataStoreWriteTenantGateSteps(GatedStoreWorld world)
{
    [Given("a data store the caller's tenant may not change")]
    public void AStoreTheCallersTenantMayNotChange() => world.Holds(callerMayChange: false);

    [Given("a data store the caller's tenant may change")]
    public void AStoreTheCallersTenantMayChange() => world.Holds(callerMayChange: true);

    [Given("a data store that cannot be read")]
    public void AStoreThatCannotBeRead() => world.CannotReadIt();

    [When("^a write of the data store (.*)$")]
    public Task AWriteOfTheStore(string change) => world.Write(change.Trim());

    [Then("the write is answered 403 with the cross-tenant refusal")]
    public void AnsweredWithTheRefusal()
    {
        world.Answered.ShouldBe(GatedStoreWorld.HostAnswer(world.Refusal));
        world.Answered!.Status.ShouldBe(403);
    }

    [Then("the write is answered with the read's own status and code")]
    public void AnsweredWithTheReadsOwn() => world.Answered.ShouldBe(GatedStoreWorld.HostAnswer(world.ReadFailure.WithoutValue()));

    [Then("the write is answered with a code numbered {int}")]
    public void AnsweredWithTheNumber(int number)
    {
        var code = world.Answered.ShouldNotBeNull().Code;
        code.EndsWith(number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal).ShouldBeTrue(code);
    }

    [Then("only the data store and its tenant gate were asked")]
    public void OnlyTheStoreAndItsGate() => world.OnlyTheStoreAndItsGateWereAsked();
}
