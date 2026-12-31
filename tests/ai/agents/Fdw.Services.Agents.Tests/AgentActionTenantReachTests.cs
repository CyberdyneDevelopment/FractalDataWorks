using System;
using System.Linq;
using System.Threading.Tasks;

namespace Fdw.Services.Agents.Tests;

/// <summary>
/// FDW-9247: the agent action list, get, approve and deny answer the tenants the caller reaches. Two tenants' rows are held in one store, the filter of every command is applied to them, and the
/// callers are people of one tenant or the other; an action the caller does not reach answers what an action that is not there answers, and its row is left as it was.
/// </summary>
public sealed class AgentActionTenantReachTests
{
    private const string NotFound = "AGENTS-31000";
    private const string ReviewNotFound = "AGENTS-31001";
    private const string CallerRequired = "AGENTS-51001";
    private const string Read = "agent-actions:read";
    private const string Manage = "agent-actions:manage";

    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    private static (AgentActionRowsStore Store, Fdw.Services.Agents.Abstractions.AgentActionRecord OfA, Fdw.Services.Agents.Abstractions.AgentActionRecord OfB) Rows()
    {
        var store = new AgentActionRowsStore();
        store.Pending(TenantA);
        return (store, store.Actions[0], store.Pending(TenantB));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AListAnswersOnlyTheActionsOfTheCallersTenant()
    {
        var (store, ofA, ofB) = Rows();

        store.SignIn(TenantA, Read);
        var asA = await store.Service.List(null, TestContext.Current.CancellationToken);
        store.SignIn(TenantB, Read);
        var asB = await store.Service.List(null, TestContext.Current.CancellationToken);

        asA.HasSucceeded(out var ofTenantA).ShouldBeTrue();
        ofTenantA.ShouldNotBeNull().Select(a => a.Id).ShouldBe([ofA.Id]);
        asB.HasSucceeded(out var ofTenantB).ShouldBeTrue();
        ofTenantB.ShouldNotBeNull().Select(a => a.Id).ShouldBe([ofB.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AListByStatusAnswersOnlyTheActionsOfTheCallersTenant()
    {
        var (store, ofA, _) = Rows();
        store.SignIn(TenantA, Read);

        var result = await store.Service.List("Pending", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var actions).ShouldBeTrue();
        actions.ShouldNotBeNull().Select(a => a.Id).ShouldBe([ofA.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnActionOfTheCallersTenantIsAnsweredByItsId()
    {
        var (store, ofA, _) = Rows();
        store.SignIn(TenantA, Read);

        var result = await store.Service.Get(ofA.Id, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var action).ShouldBeTrue();
        action.ShouldNotBeNull().Id.ShouldBe(ofA.Id);
        action.TenantId.ShouldBe(TenantA);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnActionOfAnotherTenantAndOneThatIsNotThereAnswerTheSameNotFound()
    {
        var (store, _, ofB) = Rows();
        store.SignIn(TenantA, Read);

        var anotherTenant = await store.Service.Get(ofB.Id, TestContext.Current.CancellationToken);
        var none = await store.Service.Get(Guid.NewGuid(), TestContext.Current.CancellationToken);

        foreach (var answer in new[] { anotherTenant, none })
        {
            answer.IsFailure.ShouldBeTrue();
            answer.Messages.ShouldContain(m => m.Code == NotFound);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnActionOfAnotherTenantIsNotApprovedAndItsRowIsLeftAsItWas()
    {
        var (store, _, ofB) = Rows();
        store.SignIn(TenantA, Manage);

        var result = await store.Service.Approve(ofB.Id, "reviewer", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == ReviewNotFound);
        ofB.Status.ShouldBe("Pending");
        ofB.ReviewedBy.ShouldBeNull();
        ofB.ReviewedAt.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnActionOfAnotherTenantIsNotDeniedAndItsRowIsLeftAsItWas()
    {
        var (store, _, ofB) = Rows();
        store.SignIn(TenantA, Manage);

        var result = await store.Service.Deny(ofB.Id, "reviewer", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == ReviewNotFound);
        ofB.Status.ShouldBe("Pending");
        ofB.ReviewedBy.ShouldBeNull();
        ofB.ReviewedAt.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnActionOfTheCallersTenantIsApprovedAndOnlyItsOwnRowChanges()
    {
        var (store, ofA, ofB) = Rows();
        store.SignIn(TenantA, Manage);

        var result = await store.Service.Approve(ofA.Id, "reviewer", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        ofA.Status.ShouldBe("Approved");
        ofA.ReviewedBy.ShouldBe("reviewer");
        ofB.Status.ShouldBe("Pending");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWithNoSignedInPersonOrNoTenantIsRefusedWithACodeAndAnsweredNothing()
    {
        var (store, ofA, _) = Rows();
        var cancellationToken = TestContext.Current.CancellationToken;

        store.SignOut();
        var signedOut = await store.Service.List(null, cancellationToken);
        store.SignIn(null, Read, Manage);
        var noTenantList = await store.Service.List(null, cancellationToken);
        var noTenantGet = await store.Service.Get(ofA.Id, cancellationToken);
        var noTenantApprove = await store.Service.Approve(ofA.Id, "reviewer", cancellationToken);

        signedOut.IsFailure.ShouldBeTrue();
        signedOut.Messages.ShouldContain(m => m.Code == CallerRequired);
        noTenantList.Messages.ShouldContain(m => m.Code == CallerRequired);
        noTenantGet.Messages.ShouldContain(m => m.Code == CallerRequired);
        noTenantApprove.Messages.ShouldContain(m => m.Code == CallerRequired);
        ofA.Status.ShouldBe("Pending");
    }
}
