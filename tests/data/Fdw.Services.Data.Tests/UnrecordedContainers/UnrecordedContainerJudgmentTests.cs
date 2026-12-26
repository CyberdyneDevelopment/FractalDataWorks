using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.UnrecordedContainers;

/// <summary>
/// FDW-7988: a container the caller's recorded read did not find is judged by the setting, by what the caller sees of the store and the path, and by whether
/// the table is recorded where the caller cannot see it. "Not recorded" and "recorded but hidden" are different answers, and a read that broke is neither.
/// </summary>
public sealed class UnrecordedContainerJudgmentTests
{
    private static readonly Guid Connection = Guid.NewGuid();
    private static readonly Guid OtherConnection = Guid.NewGuid();
    private static readonly Guid Tenant = Guid.NewGuid();

    private readonly TestAccessor _accessor = new();
    private readonly UnrecordedStores _stores;
    private readonly Mock<IUnrecordedContainerPolicy> _policy = new();
    private readonly IAuthenticationContext _caller;

    public UnrecordedContainerJudgmentTests()
    {
        _stores = new UnrecordedStores(_accessor);
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        _caller = caller.Object;
        _accessor.Current = _caller;
        Allowed(true);
    }

    private void Allowed(bool allowed)
        => _policy.Setup(p => p.Allows(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<bool>.Success(allowed));

    private UnrecordedContainerJudgment Build(IUnrecordedContainerPolicy? policy)
        => new(_stores.Provider.Object, policy, _accessor, NullLogger.Instance);

    private Task<IGenericResult<UnrecordedContainerStanding>> Judge(IUnrecordedContainerPolicy? policy = null)
        => Build(policy ?? _policy.Object).Judge("Feeds", "tmp", "orders", TestContext.Current.CancellationToken);

    private static UnrecordedContainerStanding Standing(IGenericResult<UnrecordedContainerStanding> judged)
    {
        judged.IsSuccess.ShouldBeTrue(judged.CurrentMessage);
        return judged.Value.ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATableNotRecordedAnywhereMayBeLookedUpInItsPath()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", []));

        var standing = Standing(await Judge());

        standing.MayLookUp.ShouldBeTrue();
        standing.PathValue.ShouldBe("staging");
        _stores.SystemReadAsSystem.ShouldBeTrue();
        _accessor.Current.ShouldBeSameAs(_caller);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATableRecordedWhereTheCallerCannotSeeItIsRefusedInTheWordsOfToday()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", ["orders"]));

        var standing = Standing(await Judge());

        standing.MayLookUp.ShouldBeFalse();
        standing.Refusal.ShouldBe("container 'orders' in path 'tmp' of data store 'Feeds' is not visible to the caller");
    }

    // FDW-10875: the system's list holds two tenants' stores of one name; each is looked into.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATableRecordedInAnotherTenantsStoreOfTheSameNameIsHidden()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", ["orders"]));

        Standing(await Judge()).MayLookUp.ShouldBeFalse();
        _stores.SystemReads.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnotherSpellingOfAHiddenTableIsStillHidden()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", ["ORDERS"]));

        (await Judge()).Value.ShouldNotBeNull().MayLookUp.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATableRecordedUnderAnotherPathToTheSameSchemaIsHidden()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", []), ("landing", "STAGING", ["orders"]));

        (await Judge()).Value.ShouldNotBeNull().MayLookUp.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATableRecordedInAnotherStoreOnTheSameConnectionIsHidden()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Secrets", Connection, ("vault", "staging", ["orders"]));

        (await Judge()).Value.ShouldNotBeNull().MayLookUp.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStoreOnTheConnectionThatIsGoneWhenTheSystemReadsItHoldsNothing()
    {
        // Arrange: the system's list holds Archive, on the same connection, but Archive is gone by the time the system reads it.
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemFindsGone("Archive", Connection);

        // Act
        var standing = Standing(await Judge());

        // Assert: a store not there holds nothing, so the table is not recorded; the read is neither thrown nor answered as broken.
        standing.MayLookUp.ShouldBeTrue();
        standing.PathValue.ShouldBe("staging");
        _stores.SystemReads.ShouldBe(2);
        _accessor.Current.ShouldBeSameAs(_caller);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task ATableRecordedOnAnotherConnectionIsNotCompared()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.SystemSees("Elsewhere", OtherConnection, ("tmp", "staging", ["orders"]));

        (await Judge()).Value.ShouldNotBeNull().MayLookUp.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ThePathMustBeVisibleToTheCaller()
    {
        _stores.CallerSees("Feeds", Connection, ("landing", "landing", []));

        Standing(await Judge()).Refusal.ShouldBe("path 'tmp' of data store 'Feeds' is not visible to the caller");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheStoreMustBeVisibleToTheCaller()
    {
        Standing(await Judge()).Refusal.ShouldBe("data store 'Feeds' is not visible to the caller");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheSettingRefusedReadsNoStore()
    {
        Allowed(false);

        var standing = Standing(await Judge());

        standing.Refusal.ShouldNotBeNull().ShouldContain(UnrecordedContainerOption.UnrecordedContainersInRuns);
        _stores.Provider.Invocations.Count.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ASettingThatCouldNotBeReadIsTheAnswerAndNotARefusal()
    {
        _policy.Setup(p => p.Allows(Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Failure(new GenericMessage(MessageSeverity.Error, "the setting could not be read", "UNRECORDEDUSE-72961")));

        var judged = await Judge();

        judged.IsFailure.ShouldBeTrue();
        judged.Messages.Select(message => message.Code).ShouldContain("UNRECORDEDUSE-72961");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task AHostWithoutThePolicyFailsWithItsOwnCode()
    {
        var judged = await Build(null).Judge("Feeds", "tmp", "orders", TestContext.Current.CancellationToken);

        judged.IsFailure.ShouldBeTrue();
        judged.Messages.Select(message => message.Code).ShouldContain("UNRECORDED-91005");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task ACallersReadThatBrokeIsReturnedAndNeverAnsweredAsARefusal()
    {
        _stores.CallerAnswer = GenericResult<IDataStoreImplementationConfiguration>.Failure(new GenericMessage("the read broke"));

        var judged = await Judge();

        judged.IsFailure.ShouldBeTrue();
        judged.CurrentMessage.ShouldNotBeNull().ShouldContain("the read broke");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnElevatedReadThatBrokeIsReturnedAndNeverAnsweredAsNotRecorded()
    {
        _stores.CallerSees("Feeds", Connection, ("tmp", "staging", []));
        _stores.ListAnswer = GenericResult<System.Collections.Generic.IReadOnlyList<IDataStoreImplementationConfiguration>>.Failure(new GenericMessage("the list broke"));

        var judged = await Judge();

        judged.IsFailure.ShouldBeTrue();
        judged.CurrentMessage.ShouldNotBeNull().ShouldContain("the list broke");
        _accessor.Current.ShouldBeSameAs(_caller);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "CoreFramework")]
    public async Task ACancelDuringABrokenReadIsPassedUpAsACancel()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        _stores.CallerAnswer = GenericResult<IDataStoreImplementationConfiguration>.Failure(new GenericMessage("cancelled"));

        await Should.ThrowAsync<OperationCanceledException>(() => Build(_policy.Object).Judge("Feeds", "tmp", "orders", cancel.Token));
    }
}
