using System;
using System.Linq;
using System.Threading.Tasks;

namespace Fdw.Services.Messaging.Tests;

/// <summary>
/// FDW-9215: the pending access requests and a message read by id carry the caller's tenant and recipient. Two tenants' rows are held in one store, the filter of every command is applied to them, and
/// the callers are people of one tenant or the other; a row the caller does not reach answers what a row that is not there answers.
/// </summary>
public sealed class MessagingTenantReachTests
{
    private const string NotFound = "MESSAGING-31000";
    private const string RequestNotFound = "MESSAGING-31001";
    private const string MessageCallerRequired = "MESSAGING-51020";
    private const string RequestCallerRequired = "MESSAGING-51021";
    private const string ReadMessages = "messages:read";
    private const string ManageRequests = "access-requests:manage";

    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();
    private static readonly Guid Carla = Guid.NewGuid();

    private static (MessagingRowsStore Store, MessagePayload ToAna, MessagePayload ToBen, MessagePayload ToCarla) Rows()
    {
        var store = new MessagingRowsStore();
        return (store, store.Message(TenantA, Ana), store.Message(TenantA, Ben), store.Message(TenantB, Carla));
    }

    // ── a message read by id ────────────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMessageReadByIdIsAnsweredToThePersonItIsAddressedToInTheirTenant()
    {
        var (store, toAna, _, _) = Rows();
        store.SignIn(Ana, TenantA, ReadMessages);

        var result = await store.Messaging.GetMessage(toAna.Id, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var message).ShouldBeTrue();
        message.ShouldNotBeNull().Id.ShouldBe(toAna.Id);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMessageOfAnotherTenantAnotherPersonOrNoneAnswerTheSameNotFound()
    {
        var (store, _, toBen, toCarla) = Rows();
        store.SignIn(Ana, TenantA, ReadMessages);

        var anotherTenant = await store.Messaging.GetMessage(toCarla.Id, TestContext.Current.CancellationToken);
        var anotherPerson = await store.Messaging.GetMessage(toBen.Id, TestContext.Current.CancellationToken);
        var none = await store.Messaging.GetMessage(Guid.NewGuid(), TestContext.Current.CancellationToken);

        foreach (var answer in new[] { anotherTenant, anotherPerson, none })
        {
            answer.IsFailure.ShouldBeTrue();
            answer.Messages.ShouldContain(m => m.Code == NotFound);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonOfAnotherTenantAskingForAMessageByItsIdIsAnsweredNotFound()
    {
        var (store, toAna, _, _) = Rows();
        store.SignIn(Carla, TenantB, ReadMessages);

        var result = await store.Messaging.GetMessage(toAna.Id, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == NotFound);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWithNoSignedInPersonOrNoTenantIsRefusedAndNeverAnsweredAMessage()
    {
        var (store, toAna, _, _) = Rows();

        store.SignOut();
        var signedOut = await store.Messaging.GetMessage(toAna.Id, TestContext.Current.CancellationToken);
        store.SignIn(Ana, null, ReadMessages);
        var noTenant = await store.Messaging.GetMessage(toAna.Id, TestContext.Current.CancellationToken);

        foreach (var answer in new[] { signedOut, noTenant })
        {
            answer.IsFailure.ShouldBeTrue();
            answer.Messages.ShouldContain(m => m.Code == MessageCallerRequired);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task OnlyTheRecipientInTheirTenantMarksAMessageRead()
    {
        var (store, toAna, _, toCarla) = Rows();

        store.SignIn(Ana, TenantA, ReadMessages);
        var otherTenants = await store.Messaging.MarkRead(toCarla.Id, TestContext.Current.CancellationToken);
        store.SignIn(Carla, TenantB, ReadMessages);
        var otherPersons = await store.Messaging.MarkRead(toAna.Id, TestContext.Current.CancellationToken);

        otherTenants.IsFailure.ShouldBeTrue();
        otherTenants.Messages.ShouldContain(m => m.Code == NotFound);
        otherPersons.IsFailure.ShouldBeTrue();
        otherPersons.Messages.ShouldContain(m => m.Code == NotFound);
        toAna.Status.ShouldBe("New");
        toCarla.Status.ShouldBe("New");

        store.SignIn(Ana, TenantA, ReadMessages);
        var own = await store.Messaging.MarkRead(toAna.Id, TestContext.Current.CancellationToken);

        own.IsSuccess.ShouldBeTrue();
        toAna.Status.ShouldBe("Read");
        toCarla.Status.ShouldBe("New");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task OnlyTheRecipientInTheirTenantArchivesAMessage()
    {
        var (store, toAna, toBen, _) = Rows();

        store.SignIn(Ana, TenantA, ReadMessages);
        var anotherPersons = await store.Messaging.Archive(toBen.Id, TestContext.Current.CancellationToken);

        anotherPersons.IsFailure.ShouldBeTrue();
        anotherPersons.Messages.ShouldContain(m => m.Code == NotFound);
        toBen.Status.ShouldBe("New");

        var own = await store.Messaging.Archive(toAna.Id, TestContext.Current.CancellationToken);

        own.IsSuccess.ShouldBeTrue();
        toAna.Status.ShouldBe("Archived");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnAlertOfAMessageOfAnotherTenantOrPersonIsNotThere()
    {
        var (store, toAna, toBen, toCarla) = Rows();
        store.SignIn(Ana, TenantA, ReadMessages);

        var own = await store.Messaging.Find(toAna.Id, TestContext.Current.CancellationToken);
        var anotherPerson = await store.Messaging.Find(toBen.Id, TestContext.Current.CancellationToken);
        var anotherTenant = await store.Messaging.Find(toCarla.Id, TestContext.Current.CancellationToken);

        own.ShouldHaveSucceeded().ShouldNotBeNull();
        anotherPerson.IsNone.ShouldBeTrue(anotherPerson.CurrentMessage);
        anotherTenant.IsNone.ShouldBeTrue(anotherTenant.CurrentMessage);
    }

    // ── the pending access requests ─────────────────────────────────────────

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ThePendingAccessRequestsAreThoseOfTheTenantTheCallerActsIn()
    {
        var store = new MessagingRowsStore();
        var inA = store.PendingRequest(TenantA);
        var alsoInA = store.PendingRequest(TenantA);
        var inB = store.PendingRequest(TenantB);

        store.SignIn(Ana, TenantA, ManageRequests);
        var forA = await store.AccessRequests.GetPending(TenantA, TestContext.Current.CancellationToken);
        store.SignIn(Carla, TenantB, ManageRequests);
        var forB = await store.AccessRequests.GetPending(TenantB, TestContext.Current.CancellationToken);

        forA.HasSucceeded(out var pendingInA).ShouldBeTrue();
        pendingInA.ShouldNotBeNull().Select(r => r.Id).Order().ToList().ShouldBe(new[] { inA.Id, alsoInA.Id }.Order().ToList());
        forB.HasSucceeded(out var pendingInB).ShouldBeTrue();
        pendingInB.ShouldNotBeNull().Select(r => r.Id).ToList().ShouldBe([inB.Id]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantTheCallerDoesNotReachHasNoPendingRequestsToThem()
    {
        var store = new MessagingRowsStore();
        store.PendingRequest(TenantA);
        store.SignIn(Carla, TenantB, ManageRequests);

        var result = await store.AccessRequests.GetPending(TenantA, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var pending).ShouldBeTrue();
        pending.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AListOfPendingRequestsWithNoTenantOrNoSignedInPersonIsRefusedAndNeverAnsweredEveryTenants()
    {
        var store = new MessagingRowsStore();
        store.PendingRequest(TenantA);
        store.PendingRequest(TenantB);

        store.SignIn(Ana, TenantA, ManageRequests);
        var noTenantNamed = await store.AccessRequests.GetPending(null, TestContext.Current.CancellationToken);
        store.SignOut();
        var signedOut = await store.AccessRequests.GetPending(TenantA, TestContext.Current.CancellationToken);
        store.SignIn(Ana, null, ManageRequests);
        var noTenantActed = await store.AccessRequests.GetPending(TenantA, TestContext.Current.CancellationToken);

        foreach (var answer in new[] { noTenantNamed, signedOut, noTenantActed })
        {
            answer.IsFailure.ShouldBeTrue();
            answer.Messages.ShouldContain(m => m.Code == RequestCallerRequired);
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task OnlyAReviewerOfTheRequestsTenantApprovesOrDeniesItsRequest()
    {
        var store = new MessagingRowsStore();
        var inA = store.PendingRequest(TenantA);
        var alsoInA = store.PendingRequest(TenantA);

        store.SignIn(Carla, TenantB, ManageRequests);
        var approvedFromB = await store.AccessRequests.Approve(inA.Id, Carla, null, TestContext.Current.CancellationToken);
        var deniedFromB = await store.AccessRequests.Deny(alsoInA.Id, Carla, null, TestContext.Current.CancellationToken);

        approvedFromB.IsFailure.ShouldBeTrue();
        approvedFromB.Messages.ShouldContain(m => m.Code == RequestNotFound);
        deniedFromB.IsFailure.ShouldBeTrue();
        deniedFromB.Messages.ShouldContain(m => m.Code == RequestNotFound);
        inA.Status.ShouldBe("Pending");
        alsoInA.Status.ShouldBe("Pending");

        store.SignIn(Ana, TenantA, ManageRequests);
        var approved = await store.AccessRequests.Approve(inA.Id, Ana, null, TestContext.Current.CancellationToken);
        var denied = await store.AccessRequests.Deny(alsoInA.Id, Ana, null, TestContext.Current.CancellationToken);

        approved.IsSuccess.ShouldBeTrue();
        denied.IsSuccess.ShouldBeTrue();
        inA.Status.ShouldBe("Approved");
        alsoInA.Status.ShouldBe("Denied");
    }
}
